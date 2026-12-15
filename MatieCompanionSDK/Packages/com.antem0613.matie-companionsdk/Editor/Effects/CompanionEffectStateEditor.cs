using System.Collections.Generic;
using Antem0613.MatieCoreSDK;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 状態に置くエフェクト（CompanionEffectState）のインスペクター（DesktopAgent の spec/sdk.md §2.7）。
/// エフェクトは、開いているシーン（またはプレハブ）のキャラクターから選ぶ（パスを手で書かなくてよい）。
/// コントローラーはシーンのオブジェクトを参照できないので、選んだものはキャラクターのルートからのパスとして保存する
/// </summary>
[CustomEditor(typeof(CompanionEffectState))]
public class CompanionEffectStateEditor : Editor
{
    static int _characterIndex;

    public override void OnInspectorGUI()
    {
        var state = (CompanionEffectState)target;
        var characters = FindCharacters();

        Transform character = null;
        if (characters.Count == 0)
        {
            EditorGUILayout.HelpBox("開いているシーンにキャラクター（CompanionDescripter）がないので、エフェクトを選べません。パスを直接書くこともできます。", MessageType.Info);
        }
        else
        {
            var names = characters.ConvertAll(c => c.name).ToArray();
            _characterIndex = Mathf.Clamp(_characterIndex, 0, characters.Count - 1);
            _characterIndex = EditorGUILayout.Popup("キャラクター", _characterIndex, names);
            character = characters[_characterIndex];
        }

        EditorGUILayout.Space();
        int removeIndex = -1;
        for (int i = 0; i < state.effects.Count; i++)
        {
            var entry = state.effects[i];
            if (entry == null) continue;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    string path = EditorGUILayout.TextField("エフェクト", entry.path);
                    if (EditorGUI.EndChangeCheck()) Change(state, () => entry.path = path);

                    using (new EditorGUI.DisabledScope(character == null))
                    {
                        if (GUILayout.Button("選ぶ", GUILayout.Width(48))) ShowPicker(state, entry, character);
                    }
                    if (GUILayout.Button("×", GUILayout.Width(22))) removeIndex = i;
                }

                EditorGUI.BeginChangeCheck();
                var onEnter = (CompanionEffectAction)EditorGUILayout.EnumPopup("入ったとき", entry.onEnter);
                var onExit = (CompanionEffectAction)EditorGUILayout.EnumPopup("出たとき", entry.onExit);
                if (EditorGUI.EndChangeCheck())
                {
                    Change(state, () =>
                    {
                        entry.onEnter = onEnter;
                        entry.onExit = onExit;
                    });
                }

                if (character != null)
                {
                    var found = CompanionObjectPath.Find(character, entry.path);
                    if (found == null)
                    {
                        EditorGUILayout.HelpBox($"{character.name} の中に見つかりません。", MessageType.Warning);
                    }
                    else if (CompanionEffectPlayer.PlaysOnAwake(found.gameObject))
                    {
                        EditorGUILayout.HelpBox("最初から再生されます。オブジェクトを非アクティブにするか、Play On Awake を切ってください。", MessageType.Warning);
                    }
                }
            }
        }

        if (removeIndex >= 0) Change(state, () => state.effects.RemoveAt(removeIndex));

        if (GUILayout.Button("エフェクトを追加"))
        {
            Change(state, () => state.effects.Add(new CompanionEffectEntry()));
        }

        EditorGUILayout.HelpBox(
            "「出たとき」の停止は、同じエフェクトを再生しているほかの状態がなくなったときに効きます。" +
            "エフェクトはキャラクターのウィンドウの外では切れます。クリックはエフェクトの部分を通り抜けます。" +
            "動きはエミュレーターの右クリックのメニュー（行動の強制・トリガーの発火）で確かめられます。",
            MessageType.None);
    }

    static void Change(CompanionEffectState state, System.Action change)
    {
        Undo.RecordObject(state, "エフェクトの指定を変える");
        change();
        EditorUtility.SetDirty(state);
    }

    static void ShowPicker(CompanionEffectState state, CompanionEffectEntry entry, Transform character)
    {
        var menu = new GenericMenu();
        var candidates = FindEffectObjects(character);
        if (candidates.Count == 0)
        {
            menu.AddDisabledItem(new GUIContent("エフェクト（ParticleSystem・TrailRenderer・LineRenderer）がありません"));
        }
        foreach (var candidate in candidates)
        {
            if (!CompanionObjectPath.TryGetPath(character, candidate, out var path)) continue;
            menu.AddItem(new GUIContent(path.Replace('/', '∕')), path == entry.path, () => Change(state, () => entry.path = path));
        }
        menu.ShowAsContext();
    }

    /// <summary>開いているプレハブ（プレハブモード）か、開いているシーンのキャラクター</summary>
    static List<Transform> FindCharacters()
    {
        var result = new List<Transform>();
        var stage = PrefabStageUtility.GetCurrentPrefabStage();
        if (stage != null)
        {
            foreach (var descriptor in stage.prefabContentsRoot.GetComponentsInChildren<CompanionDescripter>(true)) result.Add(descriptor.transform);
            return result;
        }

        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            var scene = SceneManager.GetSceneAt(i);
            if (!scene.isLoaded) continue;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var descriptor in root.GetComponentsInChildren<CompanionDescripter>(true)) result.Add(descriptor.transform);
            }
        }
        return result;
    }

    /// <summary>エフェクトのコンポーネントを持つオブジェクトのうち、上にエフェクトのオブジェクトがないもの（入れ子のパーティクルは親だけ）</summary>
    public static List<Transform> FindEffectObjects(Transform character)
    {
        var result = new List<Transform>();
        if (character == null) return result;

        foreach (var transform in character.GetComponentsInChildren<Transform>(true))
        {
            if (transform == character || !IsEffect(transform)) continue;

            bool nested = false;
            for (var parent = transform.parent; parent != null && parent != character; parent = parent.parent)
            {
                if (IsEffect(parent))
                {
                    nested = true;
                    break;
                }
            }
            if (!nested) result.Add(transform);
        }
        return result;
    }

    static bool IsEffect(Transform transform)
    {
        return transform.GetComponent<ParticleSystem>() != null
            || transform.GetComponent<TrailRenderer>() != null
            || transform.GetComponent<LineRenderer>() != null;
    }
}

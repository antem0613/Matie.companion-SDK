using System;
using System.Collections.Generic;
using System.Linq;
using Antem0613.MatieCoreSDK;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 表情とリップシンク（<see cref="CompanionFace"/>）を置く・シェイプキーを名前から割り当てる（CompanionDescripter のインスペクターとメニューで使う）
/// </summary>
public static class CompanionFaceTools
{
    /// <summary>
    /// 母音の口の形のシェイプキーの名前の候補（小文字。名前の最後の「.」より後ろと比べる）。
    /// VRChat（vrc.v_aa）・VRoid（Fcl_MTH_A）・MMD（あ）・Unity-chan（MTH_A）などの名前
    /// </summary>
    static readonly Dictionary<string, string[]> MouthNames = new Dictionary<string, string[]>
    {
        { CompanionLipSyncPhonemes.A, new[] { "v_aa", "fcl_mth_a", "mth_a", "mouth_a", "a", "あ", "aa" } },
        { CompanionLipSyncPhonemes.I, new[] { "v_ih", "fcl_mth_i", "mth_i", "mouth_i", "i", "い", "ih" } },
        { CompanionLipSyncPhonemes.U, new[] { "v_ou", "fcl_mth_u", "mth_u", "mouth_u", "u", "う", "ou" } },
        { CompanionLipSyncPhonemes.E, new[] { "v_e", "fcl_mth_e", "mth_e", "mouth_e", "e", "え", "ee" } },
        { CompanionLipSyncPhonemes.O, new[] { "v_oh", "fcl_mth_o", "mth_o", "mouth_o", "o", "お", "oh" } },
    };

    /// <summary>
    /// 表情のシェイプキーの名前に含まれる言葉の候補（小文字）。表情は目・眉・口でメッシュが分かれていることがあるので、メッシュごとに 1 つずつ探す
    /// </summary>
    static readonly Dictionary<string, string[]> ExpressionWords = new Dictionary<string, string[]>
    {
        { CompanionEmotions.Happy, new[] { "fcl_all_joy", "joy", "happy", "smile", "笑" } },
        { CompanionEmotions.Angry, new[] { "fcl_all_angry", "angry", "anger", "怒" } },
        { CompanionEmotions.Sad, new[] { "fcl_all_sorrow", "sorrow", "sad", "悲", "困" } },
        { CompanionEmotions.Relaxed, new[] { "fcl_all_fun", "relax", "fun", "calm", "なごみ" } },
        { CompanionEmotions.Surprised, new[] { "fcl_all_surprised", "surprised", "surprise", "驚", "びっくり" } },
    };

    /// <summary>
    /// 表情のシェイプキーの名前の略語（小文字）。名前を「_」「.」などで区切った語（末尾の数字を除く）と一致するものだけ（例: Unity-chan の EYE_ANG1・MTH_SAP・BLW_CONF）。
    /// 短いので、名前の一部に含まれるだけでは選ばない
    /// </summary>
    static readonly Dictionary<string, string[]> ExpressionTokens = new Dictionary<string, string[]>
    {
        { CompanionEmotions.Happy, new[] { "smi" } },
        { CompanionEmotions.Angry, new[] { "ang" } },
        { CompanionEmotions.Sad, new[] { "conf", "cry" } },
        { CompanionEmotions.Relaxed, new[] { "calm" } },
        { CompanionEmotions.Surprised, new[] { "sap", "surp" } },
    };

    public static CompanionFace Find(GameObject root) => root != null ? root.GetComponentInChildren<CompanionFace>(true) : null;

    /// <summary>
    /// セットアップ: ルートに <see cref="CompanionFace"/> がなければ付け、空いている表情・口の形に、名前から見つけたシェイプキーを入れる。
    /// 設定済みのものは変えない。付けた（または今ある）コンポーネントを返す
    /// </summary>
    public static CompanionFace Setup(GameObject root)
    {
        if (root == null) return null;

        var face = Find(root);
        if (face == null)
        {
            face = Undo.AddComponent<CompanionFace>(root);
        } else
        {
            Undo.RecordObject(face, "表情とリップシンクをセットアップ");
        }

        AutoAssign(face, root);
        EditorUtility.SetDirty(face);
        return face;
    }

    /// <summary>空いている表情・口の形に、名前から見つけたシェイプキーを入れる。入れた数を返す</summary>
    public static int AutoAssign(CompanionFace face, GameObject root)
    {
        var renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(true)
            .Where(r => r.sharedMesh != null && r.sharedMesh.blendShapeCount > 0)
            .ToArray();
        int count = 0;

        //口は 1 つのメッシュから（母音の名前がいちばん多く見つかるメッシュ）
        var mouthRenderer = renderers
            .Select(r => (renderer: r, hits: MouthNames.Count(pair => FindMouthShape(r, pair.Value) != null)))
            .Where(x => x.hits > 0)
            .OrderByDescending(x => x.hits)
            .Select(x => x.renderer)
            .FirstOrDefault();
        if (mouthRenderer != null)
        {
            foreach (var pair in MouthNames)
            {
                var set = face.GetMouth(pair.Key);
                if (set.shapes.Count > 0) continue;
                string name = FindMouthShape(mouthRenderer, pair.Value);
                if (name == null) continue;
                set.shapes.Add(new CompanionFace.Shape { renderer = mouthRenderer, blendShape = name, weight = 100f });
                count++;
            }
        }

        //表情はメッシュごとに 1 つずつ
        foreach (var pair in ExpressionWords)
        {
            var set = face.GetExpression(pair.Key);
            if (set.shapes.Count > 0) continue;
            foreach (var renderer in renderers)
            {
                string name = FindExpressionShape(renderer, pair.Value, ExpressionTokens[pair.Key]);
                if (name == null) continue;
                set.shapes.Add(new CompanionFace.Shape { renderer = renderer, blendShape = name, weight = 100f });
                count++;
            }
        }
        return count;
    }

    /// <summary>シェイプキーの名前を比べる形にする（小文字・最後の「.」より後ろ）</summary>
    public static string NormalizeName(string blendShape)
    {
        if (string.IsNullOrEmpty(blendShape)) return string.Empty;
        int dot = blendShape.LastIndexOf('.');
        return (dot >= 0 && dot < blendShape.Length - 1 ? blendShape.Substring(dot + 1) : blendShape).Trim().ToLowerInvariant();
    }

    static IEnumerable<string> ShapeNames(SkinnedMeshRenderer renderer)
    {
        var mesh = renderer.sharedMesh;
        for (int i = 0; i < mesh.blendShapeCount; i++) yield return mesh.GetBlendShapeName(i);
    }

    /// <summary>候補の順に、名前が一致するシェイプキーを探す（「vrc.v_aa」のように「.」の前があってもよい）</summary>
    static string FindMouthShape(SkinnedMeshRenderer renderer, string[] candidates)
    {
        var names = ShapeNames(renderer).ToArray();
        foreach (var candidate in candidates)
        {
            var hit = names.FirstOrDefault(n => NormalizeName(n) == candidate || n.ToLowerInvariant() == candidate);
            if (hit != null) return hit;
        }
        return null;
    }

    /// <summary>候補の順に、名前に言葉を含むシェイプキーを探す。なければ略語と一致する語を持つシェイプキーを探す</summary>
    static string FindExpressionShape(SkinnedMeshRenderer renderer, string[] words, string[] tokens)
    {
        var names = ShapeNames(renderer).ToArray();
        foreach (var word in words)
        {
            var hit = names.FirstOrDefault(n => n.ToLowerInvariant().Contains(word));
            if (hit != null) return hit;
        }
        foreach (var token in tokens)
        {
            var hit = names.FirstOrDefault(n => Tokens(n).Contains(token));
            if (hit != null) return hit;
        }
        return null;
    }

    /// <summary>名前を区切った語（小文字・末尾の数字を除く）</summary>
    static IEnumerable<string> Tokens(string name)
    {
        return name.ToLowerInvariant()
            .Split(new[] { '_', '.', '-', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9'));
    }

    /// <summary>設定済みの表情・口の形の数（シェイプキーが 1 つ以上あるもの）</summary>
    public static (int expressions, int mouths) CountAssigned(CompanionFace face)
    {
        if (face == null) return (0, 0);
        int expressions = CompanionEmotions.All.Count(e => face.GetExpression(e).shapes.Any(s => s != null && s.renderer != null));
        int mouths = CompanionLipSyncPhonemes.All.Count(p => face.GetMouth(p).shapes.Any(s => s != null && s.renderer != null));
        return (expressions, mouths);
    }
}

/// <summary><see cref="CompanionFace.Shape"/> を 1 行で出す（メッシュ・シェイプキーの選択・値）</summary>
[CustomPropertyDrawer(typeof(CompanionFace.Shape))]
public class CompanionFaceShapeDrawer : PropertyDrawer
{
    public override float GetPropertyHeight(SerializedProperty property, GUIContent label) => EditorGUIUtility.singleLineHeight;

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        var rendererProperty = property.FindPropertyRelative(nameof(CompanionFace.Shape.renderer));
        var shapeProperty = property.FindPropertyRelative(nameof(CompanionFace.Shape.blendShape));
        var weightProperty = property.FindPropertyRelative(nameof(CompanionFace.Shape.weight));

        int indent = EditorGUI.indentLevel;
        position = EditorGUI.IndentedRect(position);
        EditorGUI.indentLevel = 0;

        const float gap = 4f;
        float weightWidth = Mathf.Min(110f, position.width * 0.25f);
        float rest = position.width - weightWidth - gap * 2f;
        var rendererRect = new Rect(position.x, position.y, rest * 0.45f, position.height);
        var shapeRect = new Rect(rendererRect.xMax + gap, position.y, rest * 0.55f, position.height);
        var weightRect = new Rect(shapeRect.xMax + gap, position.y, weightWidth, position.height);

        EditorGUI.PropertyField(rendererRect, rendererProperty, GUIContent.none);

        var renderer = rendererProperty.objectReferenceValue as SkinnedMeshRenderer;
        var mesh = renderer != null ? renderer.sharedMesh : null;
        if (mesh != null && mesh.blendShapeCount > 0)
        {
            var names = Enumerable.Range(0, mesh.blendShapeCount).Select(mesh.GetBlendShapeName).ToArray();
            int current = Array.IndexOf(names, shapeProperty.stringValue);
            var options = current >= 0 ? names : new[] { string.IsNullOrEmpty(shapeProperty.stringValue) ? "（選ぶ）" : $"（見つからない: {shapeProperty.stringValue}）" }.Concat(names).ToArray();
            int shown = current >= 0 ? current : 0;
            int selected = EditorGUI.Popup(shapeRect, shown, options);
            if (selected != shown)
            {
                shapeProperty.stringValue = current >= 0 ? names[selected] : names[selected - 1];
            }
        } else
        {
            EditorGUI.PropertyField(shapeRect, shapeProperty, GUIContent.none);
        }

        float labelWidth = EditorGUIUtility.labelWidth;
        EditorGUIUtility.labelWidth = 1f;
        weightProperty.floatValue = EditorGUI.Slider(weightRect, weightProperty.floatValue, 0f, 100f);
        EditorGUIUtility.labelWidth = labelWidth;

        EditorGUI.indentLevel = indent;
    }
}

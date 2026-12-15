using UnityEditor;
using UnityEngine;

/// <summary>揺れモノのインスペクター。根元の骨から関節を並べる機能と、プレビューの操作を足す</summary>
[CustomEditor(typeof(CompanionSpringBone))]
[CanEditMultipleObjects]
public class CompanionSpringBoneEditor : Editor
{
    Transform _rootBone;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        var spring = (CompanionSpringBone)target;

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("関節を並べる", EditorStyles.boldLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            _rootBone = (Transform)EditorGUILayout.ObjectField("根元の骨", _rootBone, typeof(Transform), true);
            using (new EditorGUI.DisabledScope(_rootBone == null))
            {
                if (GUILayout.Button("根元から並べる", GUILayout.Width(110)))
                {
                    Undo.RecordObject(spring, "揺れモノの関節を並べる");
                    spring.FillJointsFrom(_rootBone);
                    EditorUtility.SetDirty(spring);
                }
            }
        }
        EditorGUILayout.HelpBox("子を 1 つずつたどって先端まで並べます（子が複数あれば最初の子）。強さなどは今の最初の関節の値を使います。", MessageType.None);

        DrawPreview(spring);
    }

    /// <summary>プレビューの操作（揺れモノ・コライダーのインスペクターで共有する）</summary>
    public static void DrawPreview(Component component)
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("プレビュー（再生しなくても動く）", EditorStyles.boldLabel);

        var root = CompanionSpringBonePreview.FindCharacterRoot(component.transform);
        bool running = CompanionSpringBonePreview.Root == root;

        using (new EditorGUILayout.HorizontalScope())
        {
            if (!running)
            {
                if (GUILayout.Button("プレビューを始める")) CompanionSpringBonePreview.Start(root);
            }
            else
            {
                if (GUILayout.Button("止める（姿勢を戻す）")) CompanionSpringBonePreview.Stop();
            }
        }

        using (new EditorGUI.DisabledScope(!running))
        using (new EditorGUILayout.HorizontalScope())
        {
            float speed = 3f * Mathf.Abs(root.transform.lossyScale.x);
            var right = root.transform.right;
            if (GUILayout.Button("← 動かす")) CompanionSpringBonePreview.Nudge(-right * speed, 0.4f);
            if (GUILayout.Button("動かす →")) CompanionSpringBonePreview.Nudge(right * speed, 0.4f);
            if (GUILayout.Button("落とす")) CompanionSpringBonePreview.Nudge(Vector3.down * speed, 0.4f);
        }

        EditorGUILayout.HelpBox(
            "ウィンドウが動いたときの揺れを試せます。シーンビューでキャラクターのルートを動かしても揺れます。" +
            "設定を変えたら、プレビューを始め直してください。止めると関節の向きを元に戻します。",
            MessageType.None);
    }
}

/// <summary>コライダー・グループのインスペクターにもプレビューの操作を出す</summary>
[CustomEditor(typeof(CompanionSpringBoneColliderGroup))]
public class CompanionSpringBoneColliderGroupEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        CompanionSpringBoneEditor.DrawPreview((Component)target);
    }
}

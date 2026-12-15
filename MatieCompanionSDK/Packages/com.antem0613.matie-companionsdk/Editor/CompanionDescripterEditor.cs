using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// CompanionDescripter のインスペクター。いつもの項目の下に、吹き出しの基準点（DesktopAgent の spec/sdk.md §2.7）の設定を出す。
/// 基準点の値は、ルートの下の <see cref="SpeechBubbleAnchor"/> のオブジェクトの位置そのもの（ここではそのオブジェクトを作る・消す・動かす）。
/// このコンポーネントを選んでいる間は、シーンビューに左右の基準点を動かすハンドルを出す
/// </summary>
[CustomEditor(typeof(CompanionDescripter))]
public class CompanionDescripterEditor : Editor
{
    static readonly Color HandleColor = new Color(0.3f, 0.75f, 1f, 1f);
    static bool s_bubbleFoldout = true;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        if (targets.Length != 1) return;
        var root = ((CompanionDescripter)target).gameObject;

        EditorGUILayout.Space();
        s_bubbleFoldout = EditorGUILayout.BeginFoldoutHeaderGroup(s_bubbleFoldout, "吹き出しの基準点");
        if (s_bubbleFoldout)
        {
            DrawBubbleAnchors(root);
        }
        EditorGUILayout.EndFoldoutHeaderGroup();
    }

    void DrawBubbleAnchors(GameObject root)
    {
        EditorGUILayout.HelpBox(
            "基準点は吹き出しのしっぽの先です。左からは左上へ、右からは右上へ吹き出しが伸びます（左右は、正面を向いたキャラクターを画面で見たときの左右）。\n" +
            "左右の両方があれば吹き出しが入る側に、片方だけならいつもその側に出ます。どちらもなければアプリの既定の位置（頭の高さ）です。\n" +
            "このコンポーネントを選んでいる間は、シーンビューのハンドルで動かせます。",
            MessageType.None);

        var all = SpeechBubbleAnchorTools.FindAll(root);

        var both = all.FirstOrDefault(a => a.side == SpeechBubbleAnchor.AnchorSide.Both);
        if (both != null)
        {
            EditorGUILayout.HelpBox("左右対称の基準点です（この点と、ルートの正中面で左右対称の点の組として書き出します）。", MessageType.Info);
            DrawPosition(root.transform, both, "位置");
            if (GUILayout.Button("左と右に分ける"))
            {
                SpeechBubbleAnchorTools.Split(root, both);
                GUIUtility.ExitGUI();
            }
            DrawDuplicateWarning(all);
            return;
        }

        var left = SpeechBubbleAnchorTools.Find(root, SpeechBubbleAnchor.AnchorSide.Left);
        var right = SpeechBubbleAnchorTools.Find(root, SpeechBubbleAnchor.AnchorSide.Right);
        DrawSide(root, SpeechBubbleAnchor.AnchorSide.Left, "左", left);
        DrawSide(root, SpeechBubbleAnchor.AnchorSide.Right, "右", right);

        if (left != null && right != null)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("左を右へ写す（左右対称）")) SpeechBubbleAnchorTools.MoveToMirrorOf(root.transform, right, left);
                if (GUILayout.Button("右を左へ写す（左右対称）")) SpeechBubbleAnchorTools.MoveToMirrorOf(root.transform, left, right);
            }
        }

        if ((left != null || right != null) && GUILayout.Button("頭の横に置き直す"))
        {
            foreach (var anchor in new[] { left, right }.Where(a => a != null))
            {
                Undo.RecordObject(anchor.transform, "吹き出しの基準点を置き直す");
                anchor.transform.position = SpeechBubbleAnchorTools.InitialPosition(root, anchor.side);
            }
        }

        DrawDuplicateWarning(all);
    }

    void DrawSide(GameObject root, SpeechBubbleAnchor.AnchorSide side, string label, SpeechBubbleAnchor anchor)
    {
        bool use = EditorGUILayout.ToggleLeft(label + "に出す", anchor != null, EditorStyles.boldLabel);
        if (use && anchor == null)
        {
            SpeechBubbleAnchorTools.Create(root, side, SpeechBubbleAnchorTools.InitialPosition(root, side));
            GUIUtility.ExitGUI();
        }
        if (!use && anchor != null)
        {
            Undo.DestroyObjectImmediate(anchor.gameObject);
            GUIUtility.ExitGUI();
        }
        if (anchor == null) return;

        using (new EditorGUI.IndentLevelScope())
        {
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.ObjectField("オブジェクト", anchor.gameObject, typeof(GameObject), true);
            }
            DrawPosition(root.transform, anchor, "位置");
        }
    }

    /// <summary>ルートから見た位置（ルートのローカル座標。書き出す値と同じ）</summary>
    static void DrawPosition(Transform root, SpeechBubbleAnchor anchor, string label)
    {
        var local = root.InverseTransformPoint(anchor.transform.position);
        EditorGUI.BeginChangeCheck();
        var edited = EditorGUILayout.Vector3Field(new GUIContent(label, "ルートから見た位置（ルートのローカル座標。+X が画面の左、+Z が正面）"), local);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(anchor.transform, "吹き出しの基準点を動かす");
            anchor.transform.position = root.TransformPoint(edited);
        }
    }

    static void DrawDuplicateWarning(SpeechBubbleAnchor[] all)
    {
        bool duplicated =
            all.Count(a => a.side != SpeechBubbleAnchor.AnchorSide.Right) > 1 ||
            all.Count(a => a.side != SpeechBubbleAnchor.AnchorSide.Left) > 1;
        if (duplicated)
        {
            EditorGUILayout.HelpBox("同じ側の基準点が複数あります。ヒエラルキーで最初のものを使います（SDK-WARN-018）。", MessageType.Warning);
        }
    }

    void OnSceneGUI()
    {
        var descriptor = (CompanionDescripter)target;
        if (descriptor == null) return;
        var root = descriptor.transform;

        foreach (var anchor in SpeechBubbleAnchorTools.FindAll(descriptor.gameObject))
        {
            var t = anchor.transform;
            float size = HandleUtility.GetHandleSize(t.position);
            Handles.color = HandleColor;
            Handles.Label(t.position + root.up * (size * 0.25f), LabelOf(anchor.side), EditorStyles.whiteBoldLabel);

            EditorGUI.BeginChangeCheck();
            var moved = Handles.PositionHandle(t.position, root.rotation);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(t, "吹き出しの基準点を動かす");
                t.position = moved;
            }
        }
    }

    static string LabelOf(SpeechBubbleAnchor.AnchorSide side)
    {
        switch (side)
        {
            case SpeechBubbleAnchor.AnchorSide.Left: return "吹き出し 左";
            case SpeechBubbleAnchor.AnchorSide.Right: return "吹き出し 右";
            default: return "吹き出し 左右対称";
        }
    }
}

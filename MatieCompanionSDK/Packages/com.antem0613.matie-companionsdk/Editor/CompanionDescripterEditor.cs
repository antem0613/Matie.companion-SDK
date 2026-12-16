using System.Linq;
using Antem0613.MatieCoreSDK;
using UnityEditor;
using UnityEngine;

/// <summary>
/// CompanionDescripter のインスペクター。いつもの項目の下に、吹き出しの基準点（DesktopAgent の spec/sdk.md §2.7）と、表情とリップシンク（§2.8）の設定を出す。
/// 基準点の値は、ルートの下の <see cref="SpeechBubbleAnchor"/> のオブジェクトの位置そのもの（ここではそのオブジェクトを作る・消す・動かす）。
/// このコンポーネントを選んでいる間は、シーンビューに左右の基準点を動かすハンドルを出す
/// </summary>
[CustomEditor(typeof(CompanionDescripter))]
public class CompanionDescripterEditor : Editor
{
    static GUIStyle s_labelStyle;
    static bool s_bubbleFoldout = true;
    static bool s_faceFoldout = true;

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

        EditorGUILayout.Space();
        s_faceFoldout = EditorGUILayout.BeginFoldoutHeaderGroup(s_faceFoldout, "表情とリップシンク");
        if (s_faceFoldout)
        {
            DrawFace(root);
        }
        EditorGUILayout.EndFoldoutHeaderGroup();
    }

    void DrawFace(GameObject root)
    {
        EditorGUILayout.HelpBox(
            "エージェントの応答の感情（neutral・happy・angry・sad・relaxed・surprised）で表情を、話している声の母音（A・I・U・E・O）で口の形を出します。\n" +
            "表情は感情ごとのアニメーションクリップです（ループ再生し、感情の強さで混ぜます。シェイプキー以外も動かせます）。CompanionFace で選んでください。\n" +
            "「セットアップ」で表情とリップシンクの設定（CompanionFace）を付け、口の形のシェイプキーを名前から割り当てます（VRChat・VRoid・MMD などの名前）。",
            MessageType.None);

        var face = CompanionFaceTools.Find(root);
        var (expressions, mouths) = CompanionFaceTools.CountAssigned(face);
        string state = face == null
            ? "表情とリップシンクの設定がありません（表情も口も動きません）。"
            : expressions + mouths == 0
                ? "表情のクリップも口の形のシェイプキーもまだありません。口の形はセットアップで名前から探します。"
                : null;
        if (state != null) EditorGUILayout.HelpBox(state, MessageType.Info);

        if (GUILayout.Button(face == null ? "セットアップ" : "空いているところを名前から割り当てる", GUILayout.Height(state != null ? 28f : 20f)))
        {
            var result = CompanionFaceTools.Setup(root);
            EditorGUIUtility.PingObject(result);
            GUIUtility.ExitGUI();
        }

        if (face == null) return;

        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.ObjectField("設定", face, typeof(CompanionFace), true);
        }
        EditorGUILayout.LabelField("表情のクリップ", $"{expressions} / {CompanionEmotions.All.Length}（{string.Join("・", CompanionEmotions.All.Where(e => face.GetExpression(e) != null))}）");
        EditorGUILayout.LabelField("口の形", $"{mouths} / {CompanionLipSyncPhonemes.All.Length}（{string.Join("・", CompanionLipSyncPhonemes.All.Where(p => face.GetMouth(p).shapes.Any(s => s != null && s.renderer != null)))}）");
    }

    void DrawBubbleAnchors(GameObject root)
    {
        EditorGUILayout.HelpBox(
            "基準点は吹き出しのしっぽの先です。左からは左上へ、右からは右上へ吹き出しが伸びます（左右は、正面を向いたキャラクターを画面で見たときの左右）。\n" +
            "「セットアップ」で左右の基準点を頭の横に置きます。このコンポーネントを選んでいる間は、シーンビューのハンドルで動かせます。\n" +
            "左右の両方があれば吹き出しが入る側に出ます。片方のオブジェクトを消すと、いつも残った側に出ます。",
            MessageType.None);

        var all = SpeechBubbleAnchorTools.FindAll(root);
        var both = all.FirstOrDefault(a => a.side == SpeechBubbleAnchor.AnchorSide.Both);
        var left = SpeechBubbleAnchorTools.Find(root, SpeechBubbleAnchor.AnchorSide.Left);
        var right = SpeechBubbleAnchorTools.Find(root, SpeechBubbleAnchor.AnchorSide.Right);

        string state = SetupState(both, left, right);
        if (state != null)
        {
            EditorGUILayout.HelpBox(state, MessageType.Info);
            if (GUILayout.Button("セットアップ", GUILayout.Height(28f)))
            {
                SpeechBubbleAnchorTools.Setup(root);
                GUIUtility.ExitGUI();
            }
        }

        if (both != null)
        {
            DrawRow(root.transform, both, "左右対称");
        }
        if (left != null) DrawRow(root.transform, left, "左");
        if (right != null) DrawRow(root.transform, right, "右");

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

    /// <summary>セットアップが要るときの説明（要らなければ null）</summary>
    static string SetupState(SpeechBubbleAnchor both, SpeechBubbleAnchor left, SpeechBubbleAnchor right)
    {
        if (both != null) return "左右対称の基準点があります（この点と左右対称の点の組として書き出します）。セットアップで左と右の 2 つに分けます。";
        if (left == null && right == null) return "基準点がありません（アプリの既定の位置に出ます）。";
        if (left == null) return "左の基準点がないので、吹き出しはいつも右に出ます。セットアップで左を足します。";
        if (right == null) return "右の基準点がないので、吹き出しはいつも左に出ます。セットアップで右を足します。";
        return null;
    }

    static void DrawRow(Transform root, SpeechBubbleAnchor anchor, string label)
    {
        EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
        using (new EditorGUI.IndentLevelScope())
        {
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.ObjectField("オブジェクト", anchor.gameObject, typeof(GameObject), true);
            }
            DrawPosition(root, anchor, "位置");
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
            Handles.color = SpeechBubbleAnchor.GizmoColor;
            Handles.Label(t.position + root.up * (size * 0.25f), LabelOf(anchor.side), LabelStyle);

            EditorGUI.BeginChangeCheck();
            var moved = Handles.PositionHandle(t.position, root.rotation);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(t, "吹き出しの基準点を動かす");
                t.position = moved;
            }
        }
    }

    /// <summary>ハンドルの名前（基準点と同じ色の太字）</summary>
    static GUIStyle LabelStyle
    {
        get
        {
            if (s_labelStyle == null)
            {
                s_labelStyle = new GUIStyle(EditorStyles.boldLabel);
                s_labelStyle.normal.textColor = SpeechBubbleAnchor.GizmoColor;
            }
            return s_labelStyle;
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

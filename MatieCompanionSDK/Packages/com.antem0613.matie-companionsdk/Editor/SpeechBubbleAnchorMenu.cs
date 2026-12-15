using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 吹き出しの基準点（<see cref="SpeechBubbleAnchor"/>）を、選んだキャラクターのルートの下に左右の組で足す（DesktopAgent の spec/sdk.md §2.7）。
/// 足したあとはシーンビューで 2 つのオブジェクトを動かして、しっぽの先の位置を決める
/// </summary>
static class SpeechBubbleAnchorMenu
{
    const string MenuPath = "GameObject/Matie.companion/吹き出しの基準点を追加";

    /// <summary>初めの位置の、頭の中心から左右へのずれと上へのずれ（拡大率 1 のときのワールドの長さ）</summary>
    const float InitialSideOffset = 0.15f;
    const float InitialUpOffset = 0.1f;

    [MenuItem(MenuPath, false, 10)]
    static void Add()
    {
        var root = FindRoot(Selection.activeGameObject);
        if (root == null) return;

        var existing = root.GetComponentsInChildren<SpeechBubbleAnchor>(true);
        bool hasLeft = existing.Any(a => a.side != SpeechBubbleAnchor.AnchorSide.Right);
        bool hasRight = existing.Any(a => a.side != SpeechBubbleAnchor.AnchorSide.Left);
        if (hasLeft && hasRight)
        {
            Selection.objects = existing.Select(a => (Object)a.gameObject).ToArray();
            EditorGUIUtility.PingObject(existing[0].gameObject);
            return;
        }

        var center = InitialCenter(root);
        float scale = Mathf.Abs(root.transform.lossyScale.x);
        //画面の左はルートの +X の側（正面を向いたキャラクターをカメラから見る）
        var sideways = root.transform.right * (InitialSideOffset * scale);
        var up = root.transform.up * (InitialUpOffset * scale);

        var created = new System.Collections.Generic.List<Object>();
        if (!hasLeft) created.Add(Create(root, "SpeechBubbleAnchor_Left", SpeechBubbleAnchor.AnchorSide.Left, center + sideways + up));
        if (!hasRight) created.Add(Create(root, "SpeechBubbleAnchor_Right", SpeechBubbleAnchor.AnchorSide.Right, center - sideways + up));
        Selection.objects = created.ToArray();
    }

    [MenuItem(MenuPath, true)]
    static bool CanAdd() => FindRoot(Selection.activeGameObject) != null;

    static GameObject Create(GameObject root, string name, SpeechBubbleAnchor.AnchorSide side, Vector3 position)
    {
        var anchor = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(anchor, "吹き出しの基準点を追加");
        anchor.transform.SetParent(root.transform, false);
        anchor.transform.position = position;
        var component = Undo.AddComponent<SpeechBubbleAnchor>(anchor);
        component.side = side;
        return anchor;
    }

    /// <summary>選んだオブジェクトか、その親で CompanionDescripter を持つもの（キャラクターのルート）</summary>
    static GameObject FindRoot(GameObject selected)
    {
        if (selected == null) return null;
        var descriptor = selected.GetComponentInParent<CompanionDescripter>(true);
        return descriptor != null ? descriptor.gameObject : null;
    }

    /// <summary>左右の真ん中の初めの位置: Humanoid なら頭、そうでなければ描画の範囲の上端</summary>
    static Vector3 InitialCenter(GameObject root)
    {
        var animator = root.GetComponent<Animator>();
        var head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
        if (head != null) return head.position;

        bool hasBounds = false;
        Bounds bounds = default;
        foreach (var renderer in root.GetComponentsInChildren<Renderer>())
        {
            if (!hasBounds) bounds = renderer.bounds;
            else bounds.Encapsulate(renderer.bounds);
            hasBounds = true;
        }
        return hasBounds ? new Vector3(bounds.center.x, bounds.max.y, bounds.center.z) : root.transform.position;
    }
}

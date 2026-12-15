using UnityEditor;
using UnityEngine;

/// <summary>
/// 吹き出しの基準点（<see cref="SpeechBubbleAnchor"/>）を、選んだキャラクターのルートの下に足す（DesktopAgent の spec/sdk.md §2.7）
/// </summary>
static class SpeechBubbleAnchorMenu
{
    const string MenuPath = "GameObject/Matie.companion/吹き出しの基準点を追加";

    [MenuItem(MenuPath, false, 10)]
    static void Add()
    {
        var root = FindRoot(Selection.activeGameObject);
        if (root == null) return;

        var existing = root.GetComponentInChildren<SpeechBubbleAnchor>(true);
        if (existing != null)
        {
            Selection.activeGameObject = existing.gameObject;
            EditorGUIUtility.PingObject(existing.gameObject);
            return;
        }

        var anchor = new GameObject("SpeechBubbleAnchor");
        Undo.RegisterCreatedObjectUndo(anchor, "吹き出しの基準点を追加");
        anchor.transform.SetParent(root.transform, false);
        anchor.transform.position = InitialPosition(root);
        Undo.AddComponent<SpeechBubbleAnchor>(anchor);
        Selection.activeGameObject = anchor;
    }

    [MenuItem(MenuPath, true)]
    static bool CanAdd() => FindRoot(Selection.activeGameObject) != null;

    /// <summary>選んだオブジェクトか、その親で CompanionDescripter を持つもの（キャラクターのルート）</summary>
    static GameObject FindRoot(GameObject selected)
    {
        if (selected == null) return null;
        var descriptor = selected.GetComponentInParent<CompanionDescripter>(true);
        return descriptor != null ? descriptor.gameObject : null;
    }

    /// <summary>初めの位置: Humanoid なら頭の少し上、そうでなければ描画の範囲の上端</summary>
    static Vector3 InitialPosition(GameObject root)
    {
        float scale = Mathf.Abs(root.transform.lossyScale.x);
        var animator = root.GetComponent<Animator>();
        var head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
        if (head != null) return head.position + root.transform.up * (0.15f * scale);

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

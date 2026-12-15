using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 吹き出しの基準点（<see cref="SpeechBubbleAnchor"/>）を、選んだキャラクターのルートの下に左右の組で足す（DesktopAgent の spec/sdk.md §2.7）。
/// 足したあとはシーンビューで 2 つのオブジェクトを動かして、しっぽの先の位置を決める（CompanionDescripter のインスペクターでも設定できる）
/// </summary>
static class SpeechBubbleAnchorMenu
{
    const string MenuPath = "GameObject/Matie.companion/吹き出しの基準点を追加";

    [MenuItem(MenuPath, false, 10)]
    static void Add()
    {
        var root = FindRoot(Selection.activeGameObject);
        if (root == null) return;

        var existing = SpeechBubbleAnchorTools.FindAll(root);
        bool hasLeft = existing.Any(a => a.side != SpeechBubbleAnchor.AnchorSide.Right);
        bool hasRight = existing.Any(a => a.side != SpeechBubbleAnchor.AnchorSide.Left);
        if (hasLeft && hasRight)
        {
            Selection.objects = existing.Select(a => (Object)a.gameObject).ToArray();
            EditorGUIUtility.PingObject(existing[0].gameObject);
            return;
        }

        var created = new List<Object>();
        foreach (var side in new[] { SpeechBubbleAnchor.AnchorSide.Left, SpeechBubbleAnchor.AnchorSide.Right })
        {
            if (side == SpeechBubbleAnchor.AnchorSide.Left ? hasLeft : hasRight) continue;
            created.Add(SpeechBubbleAnchorTools.Create(root, side, SpeechBubbleAnchorTools.InitialPosition(root, side)).gameObject);
        }
        Selection.objects = created.ToArray();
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
}

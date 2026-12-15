using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 吹き出しの基準点（<see cref="SpeechBubbleAnchor"/>）を作る・探す・動かす（メニューと CompanionDescripter のインスペクターで使う）。
/// 左右は、正面を向いたキャラクターを画面で見たときの左右（画面の左はルートの +X の側）
/// </summary>
public static class SpeechBubbleAnchorTools
{
    /// <summary>初めの位置の、頭の中心から左右へのずれと上へのずれ（拡大率 1 のときのワールドの長さ）</summary>
    const float InitialSideOffset = 0.15f;
    const float InitialUpOffset = 0.1f;

    public static SpeechBubbleAnchor[] FindAll(GameObject root)
    {
        return root != null ? root.GetComponentsInChildren<SpeechBubbleAnchor>(true) : new SpeechBubbleAnchor[0];
    }

    /// <summary>その側だけの基準点（左右対称のものは含めない）。複数あれば最初のもの（エクスポートで使うもの）</summary>
    public static SpeechBubbleAnchor Find(GameObject root, SpeechBubbleAnchor.AnchorSide side)
    {
        return FindAll(root).FirstOrDefault(a => a.side == side);
    }

    /// <summary>その側の初めの位置: Humanoid なら頭の横の少し上、そうでなければ描画の範囲の上端の横</summary>
    public static Vector3 InitialPosition(GameObject root, SpeechBubbleAnchor.AnchorSide side)
    {
        float scale = Mathf.Abs(root.transform.lossyScale.x);
        float dir = side == SpeechBubbleAnchor.AnchorSide.Right ? -1f : side == SpeechBubbleAnchor.AnchorSide.Left ? 1f : 0f;
        return InitialCenter(root)
            + root.transform.right * (dir * InitialSideOffset * scale)
            + root.transform.up * (InitialUpOffset * scale);
    }

    public static SpeechBubbleAnchor Create(GameObject root, SpeechBubbleAnchor.AnchorSide side, Vector3 position)
    {
        var anchor = new GameObject("SpeechBubbleAnchor_" + side);
        Undo.RegisterCreatedObjectUndo(anchor, "吹き出しの基準点を追加");
        anchor.transform.SetParent(root.transform, false);
        anchor.transform.position = position;
        var component = Undo.AddComponent<SpeechBubbleAnchor>(anchor);
        component.side = side;
        return component;
    }

    /// <summary>
    /// 左右の基準点をそろえる（インスペクターの「セットアップ」とメニュー）。左右対称の基準点があれば左右の 2 つに分け、
    /// なければ足りない側を頭の横に作る。作った・変えた基準点を返す
    /// </summary>
    public static SpeechBubbleAnchor[] Setup(GameObject root)
    {
        var all = FindAll(root);
        var both = all.FirstOrDefault(a => a.side == SpeechBubbleAnchor.AnchorSide.Both);
        if (both != null)
        {
            Split(root, both);
            return new[] { Find(root, SpeechBubbleAnchor.AnchorSide.Left), Find(root, SpeechBubbleAnchor.AnchorSide.Right) };
        }

        var result = new System.Collections.Generic.List<SpeechBubbleAnchor>();
        foreach (var side in new[] { SpeechBubbleAnchor.AnchorSide.Left, SpeechBubbleAnchor.AnchorSide.Right })
        {
            var existing = Find(root, side);
            result.Add(existing != null ? existing : Create(root, side, InitialPosition(root, side)));
        }
        return result.ToArray();
    }

    /// <summary>ルートの正中面で左右対称の位置</summary>
    public static Vector3 Mirror(Transform root, Vector3 position)
    {
        var local = root.InverseTransformPoint(position);
        return root.TransformPoint(new Vector3(-local.x, local.y, local.z));
    }

    /// <summary>左右対称の基準点を、左と右の 2 つに分ける（この点を、+X の側なら左に、そうでなければ右にする）</summary>
    public static void Split(GameObject root, SpeechBubbleAnchor both)
    {
        bool isLeft = root.transform.InverseTransformPoint(both.transform.position).x >= 0f;
        Undo.RecordObject(both, "吹き出しの基準点を左右に分ける");
        both.side = isLeft ? SpeechBubbleAnchor.AnchorSide.Left : SpeechBubbleAnchor.AnchorSide.Right;
        Undo.RecordObject(both.gameObject, "吹き出しの基準点を左右に分ける");
        both.gameObject.name = "SpeechBubbleAnchor_" + both.side;

        var other = isLeft ? SpeechBubbleAnchor.AnchorSide.Right : SpeechBubbleAnchor.AnchorSide.Left;
        Create(root, other, Mirror(root.transform, both.transform.position));
    }

    /// <summary>基準点を、もう一方の基準点と左右対称の位置へ動かす</summary>
    public static void MoveToMirrorOf(Transform root, SpeechBubbleAnchor target, SpeechBubbleAnchor source)
    {
        Undo.RecordObject(target.transform, "吹き出しの基準点を左右対称にする");
        target.transform.position = Mirror(root, source.transform.position);
    }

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

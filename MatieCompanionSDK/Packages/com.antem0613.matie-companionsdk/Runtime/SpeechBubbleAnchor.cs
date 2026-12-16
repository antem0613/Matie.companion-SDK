using Antem0613.MatieCoreSDK;
using UnityEngine;

/// <summary>
/// 吹き出しの基準点（DesktopAgent の spec/sdk.md §2.7）。キャラクターのヒエラルキーに置いた空のオブジェクトに付ける。
/// 位置は吹き出しのしっぽの先で、左の基準点からは吹き出しが左上へ、右の基準点からは右上へ伸びる。
/// エクスポート時に、正面を向いた状態でのルートからのオフセットを companion_data に書き、このコンポーネントは取り除く。
/// アプリでは、キャラクターの回転にもアニメーションにも追従しない（書き出したときの位置のまま）。
/// 左右の両方があれば、アプリは吹き出しが入る側に出す。片方だけなら、いつもその側に出す
/// </summary>
[AddComponentMenu("Matie.companion/Speech Bubble Anchor")]
public class SpeechBubbleAnchor : MonoBehaviour, ICompanionDataWriter
{
    /// <summary>どちらの側の基準点か</summary>
    public enum AnchorSide
    {
        /// <summary>この点と、ルートの正中面で左右対称の点の組（左右に分ける前のコンポーネントもこれになる）</summary>
        Both,
        /// <summary>画面で見て左（正面を向いたキャラクターの、ルートの +X の側）。吹き出しはここから左上へ伸びる</summary>
        Left,
        /// <summary>画面で見て右。吹き出しはここから右上へ伸びる</summary>
        Right,
    }

    /// <summary>アプリの吹き出しの大きさの目安（ピクセル。1 行の短い吹き出し）。シーンビューに表示する</summary>
    public static readonly Vector2 PreviewBubblePixels = new Vector2(220f, 60f);

    /// <summary>
    /// 拡大率 1 のときの、アプリの 1 ピクセルのワールドの長さ。カメラは正投影で大きさ 4（高さ 8）、
    /// 描画の高さは 1920×1080 のモニターで 1080（docs/sdk-emulator.md）
    /// </summary>
    public const float WorldUnitsPerPixel = 8f / 1080f;

    public AnchorSide side = AnchorSide.Both;

    public void WriteTo(CompanionDataWriteContext context)
    {
        var anchor = context.Data.speechBubbleAnchor;
        var point = ComputeOffset(context.Root, transform);

        if (side == AnchorSide.Both)
        {
            var (left, right) = CompanionSpeechBubbleAnchor.MirrorPair(point);
            WriteSide(context, anchor, CompanionBubbleSide.Left, left);
            WriteSide(context, anchor, CompanionBubbleSide.Right, right);
            return;
        }

        WriteSide(context, anchor, side == AnchorSide.Left ? CompanionBubbleSide.Left : CompanionBubbleSide.Right, point);
    }

    void WriteSide(CompanionDataWriteContext context, CompanionSpeechBubbleAnchor anchor, CompanionBubbleSide bubbleSide, Vector3 point)
    {
        bool already = bubbleSide == CompanionBubbleSide.Left ? anchor.hasLeft : anchor.hasRight;
        if (already)
        {
            context.Issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.WarnMultipleSpeechBubbleAnchors, name, isError: false));
            return;
        }

        anchor.SetSide(bubbleSide, point);
    }

    /// <summary>ルートのローカル座標でのオフセット（ルートの回転・スケールを除く。正面は +Z）</summary>
    public static Vector3 ComputeOffset(Transform root, Transform anchor)
    {
        return root.InverseTransformPoint(anchor.position);
    }

#if UNITY_EDITOR
    /// <summary>シーンビューの基準点と吹き出しの色（空の水色・地面の緑になじまないオレンジ）</summary>
    public static readonly Color GizmoColor = new Color(1f, 0.45f, 0.05f, 0.95f);

    void OnDrawGizmos()
    {
        var root = FindRoot();
        float scale = root != null ? Mathf.Abs(root.lossyScale.x) : 1f;
        var rotation = root != null ? root.rotation : transform.rotation;
        float dot = PreviewBubblePixels.y * WorldUnitsPerPixel * scale * 0.1f;

        Gizmos.color = GizmoColor;
        Gizmos.DrawSphere(transform.position, dot);

        if (side != AnchorSide.Both)
        {
            DrawBubble(transform.position, rotation, scale, side == AnchorSide.Left ? CompanionBubbleSide.Left : CompanionBubbleSide.Right);
            return;
        }

        if (root == null)
        {
            DrawBubble(transform.position, rotation, scale, CompanionBubbleSide.Left);
            return;
        }

        //この点と、ルートの正中面で左右対称の点
        var local = root.InverseTransformPoint(transform.position);
        var mirrored = root.TransformPoint(new Vector3(-local.x, local.y, local.z));
        Gizmos.DrawWireSphere(mirrored, dot);
        bool thisIsLeft = local.x >= 0f;
        DrawBubble(transform.position, rotation, scale, thisIsLeft ? CompanionBubbleSide.Left : CompanionBubbleSide.Right);
        DrawBubble(mirrored, rotation, scale, thisIsLeft ? CompanionBubbleSide.Right : CompanionBubbleSide.Left);
    }

    /// <summary>しっぽの先から伸びる吹き出しの目安（正面から見た四角としっぽ）。画面の左はルートの +X</summary>
    static void DrawBubble(Vector3 tip, Quaternion rotation, float scale, CompanionBubbleSide bubbleSide)
    {
        float w = PreviewBubblePixels.x * WorldUnitsPerPixel * scale;
        float h = PreviewBubblePixels.y * WorldUnitsPerPixel * scale;
        float tail = h * 0.25f;
        float dir = bubbleSide == CompanionBubbleSide.Left ? 1f : -1f;

        Gizmos.matrix = Matrix4x4.TRS(tip, rotation, Vector3.one);
        var a = new Vector3(dir * tail, tail, 0f);
        var b = new Vector3(dir * (tail + w), tail, 0f);
        var c = new Vector3(dir * (tail + w), tail + h, 0f);
        var d = new Vector3(dir * tail, tail + h, 0f);
        Gizmos.DrawLine(a, b);
        Gizmos.DrawLine(b, c);
        Gizmos.DrawLine(c, d);
        Gizmos.DrawLine(d, a);
        //しっぽ（先は基準点）
        Gizmos.DrawLine(Vector3.zero, a);
        Gizmos.DrawLine(Vector3.zero, new Vector3(dir * tail * 2f, tail, 0f));
        Gizmos.matrix = Matrix4x4.identity;
    }

    Transform FindRoot()
    {
        var descriptor = GetComponentInParent<CompanionDescripter>();
        return descriptor != null ? descriptor.transform : transform.root;
    }
#endif
}

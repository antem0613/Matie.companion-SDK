using System;
using UnityEngine;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>吹き出しを出す側（正面を向いたキャラクターを画面で見たときの左右）</summary>
    public enum CompanionBubbleSide
    {
        Left,
        Right,
    }

    /// <summary>
    /// 吹き出しの基準点（companion_data の schemaVersion 1.5 以降。左右に分けたのは 1.6 以降。DesktopAgent の spec/sdk.md §2.7）。
    /// 基準点は吹き出しのしっぽの先の位置で、左に出すときは左の基準点から左上へ、右に出すときは右の基準点から右上へ吹き出しが伸びる。
    /// キャラクターのルートからの固定の位置で、キャラクターの回転にもアニメーションにも追従しない
    /// （歩くときの ±90 度の回転などで吹き出しが振られないようにするため）
    /// </summary>
    [Serializable]
    public class CompanionSpeechBubbleAnchor
    {
        /// <summary>false（古いデータも含む）なら、アプリは Humanoid の Head ボーン → 名前で探す → ルートの順で決める</summary>
        public bool enabled;

        /// <summary>
        /// 1.5 の基準点（左右に分ける前）。正面を向いた状態での、ルートから基準点までのオフセット（ルートのローカル座標。ルートの回転・スケールは含めない）。
        /// 正面は +Z（spec/sdk.md §2.1）。左右のどちらもないときは、これをルートの正中面で左右対称にした組として使う。
        /// 1.6 のエクスポートでは、古いアプリのために左右の真ん中を書く
        /// </summary>
        public Vector3 offset;

        /// <summary>左の基準点があるか（1.6 以降）。左右の片方だけなら、吹き出しはいつもその側に出る</summary>
        public bool hasLeft;

        /// <summary>左の基準点のオフセット（offset と同じ座標）</summary>
        public Vector3 leftOffset;

        /// <summary>右の基準点があるか（1.6 以降）</summary>
        public bool hasRight;

        /// <summary>右の基準点のオフセット（offset と同じ座標）</summary>
        public Vector3 rightOffset;

        /// <summary>
        /// その側の基準点のオフセット。左右に分けた基準点がなければ、1.5 の基準点を左右対称にした組を使う。
        /// カメラは正面（+Z）から見るので、画面の左はルートの +X の側
        /// </summary>
        public bool TryGetSideOffset(CompanionBubbleSide side, out Vector3 sideOffset)
        {
            if (hasLeft || hasRight)
            {
                bool has = side == CompanionBubbleSide.Left ? hasLeft : hasRight;
                sideOffset = side == CompanionBubbleSide.Left ? leftOffset : rightOffset;
                return enabled && has;
            }

            sideOffset = default;
            if (!enabled) return false;

            var (left, right) = MirrorPair(offset);
            sideOffset = side == CompanionBubbleSide.Left ? left : right;
            return true;
        }

        /// <summary>その側の基準点があるか</summary>
        public bool HasSide(CompanionBubbleSide side) => TryGetSideOffset(side, out _);

        /// <summary>
        /// その側の基準点のワールドの位置。ルートの位置 + オフセット × キャラクターの拡大率（ルートの localScale.x。アプリとエミュレーターは一様に拡縮する）。
        /// ルートの回転は反映しない。座るときはルートごと下げるので、吹き出しも同じだけ下がる
        /// </summary>
        public bool TryGetSideWorldPosition(Transform root, CompanionBubbleSide side, out Vector3 worldPosition)
        {
            worldPosition = default;
            if (!TryGetSideOffset(side, out var sideOffset)) return false;
            worldPosition = ToWorld(root, sideOffset);
            return true;
        }

        /// <summary>1.5 の基準点のワールドの位置（左右に分けたときは左右の真ん中）</summary>
        public Vector3 GetWorldPosition(Transform root) => ToWorld(root, offset);

        /// <summary>点とその左右対称の点を、画面の左（+X の側）と右に分ける</summary>
        public static (Vector3 left, Vector3 right) MirrorPair(Vector3 point)
        {
            var mirrored = new Vector3(-point.x, point.y, point.z);
            return point.x >= 0f ? (point, mirrored) : (mirrored, point);
        }

        /// <summary>左右の基準点を入れる。offset には古いアプリのために左右の真ん中（片方だけならその点）を入れる</summary>
        public void SetSide(CompanionBubbleSide side, Vector3 sideOffset)
        {
            enabled = true;
            if (side == CompanionBubbleSide.Left)
            {
                hasLeft = true;
                leftOffset = sideOffset;
            }
            else
            {
                hasRight = true;
                rightOffset = sideOffset;
            }

            offset = hasLeft && hasRight ? (leftOffset + rightOffset) * 0.5f : sideOffset;
        }

        static Vector3 ToWorld(Transform root, Vector3 localOffset)
        {
            if (root == null) return localOffset;
            return root.position + localOffset * Mathf.Abs(root.localScale.x);
        }
    }

    /// <summary>
    /// 吹き出しを左右のどちらに出すか（アプリの CharacterSpeechBubbleUI とエミュレーターで同じ決め方）。
    /// 片方の基準点しかなければその側。両方あれば、吹き出しが入る側（両方に入るなら前と同じ側）、
    /// どちらにも入らなければ広い側（切り替えの幅つき）
    /// </summary>
    public static class CompanionBubblePlacement
    {
        /// <param name="leftSpace">左の基準点から画面の左端までの幅</param>
        /// <param name="rightSpace">右の基準点から画面の右端までの幅</param>
        /// <param name="requiredWidth">吹き出しの幅 + 余白</param>
        /// <param name="previous">前に出した側（初めはアプリの設定の側）</param>
        public static CompanionBubbleSide Resolve(bool hasLeft, bool hasRight, float leftSpace, float rightSpace,
            float requiredWidth, float hysteresis, CompanionBubbleSide previous)
        {
            if (hasLeft && !hasRight) return CompanionBubbleSide.Left;
            if (hasRight && !hasLeft) return CompanionBubbleSide.Right;

            bool canLeft = leftSpace >= requiredWidth;
            bool canRight = rightSpace >= requiredWidth;
            if (canRight && !canLeft) return CompanionBubbleSide.Right;
            if (canLeft && !canRight) return CompanionBubbleSide.Left;
            if (canLeft) return previous;

            float diff = rightSpace - leftSpace;
            hysteresis = Mathf.Max(0f, hysteresis);
            if (previous == CompanionBubbleSide.Right) return diff <= -hysteresis ? CompanionBubbleSide.Left : CompanionBubbleSide.Right;
            return diff >= hysteresis ? CompanionBubbleSide.Right : CompanionBubbleSide.Left;
        }
    }
}

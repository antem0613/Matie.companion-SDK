using System;
using UnityEngine;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// 吹き出しの基準点（companion_data の schemaVersion 1.5 以降。DesktopAgent の spec/sdk.md §2.7）。
    /// キャラクターのルートからの固定の位置で、キャラクターの回転にもアニメーションにも追従しない
    /// （歩くときの ±90 度の回転などで吹き出しが振られないようにするため）
    /// </summary>
    [Serializable]
    public class CompanionSpeechBubbleAnchor
    {
        /// <summary>false（古いデータも含む）なら、アプリは Humanoid の Head ボーン → 名前で探す → ルートの順で決める</summary>
        public bool enabled;

        /// <summary>
        /// 正面を向いた状態での、ルートから基準点までのオフセット（ルートのローカル座標。ルートの回転・スケールは含めない）。
        /// 正面は +Z（spec/sdk.md §2.1）
        /// </summary>
        public Vector3 offset;

        /// <summary>
        /// 基準点のワールドの位置。ルートの位置 + オフセット × キャラクターの拡大率（ルートの localScale.x。アプリとエミュレーターは一様に拡縮する）。
        /// ルートの回転は反映しない。座るときはルートごと下げるので、吹き出しも同じだけ下がる
        /// </summary>
        public Vector3 GetWorldPosition(Transform root)
        {
            if (root == null) return offset;
            return root.position + offset * Mathf.Abs(root.localScale.x);
        }
    }
}

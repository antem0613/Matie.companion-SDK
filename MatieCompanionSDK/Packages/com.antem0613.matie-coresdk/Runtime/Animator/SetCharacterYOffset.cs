using UnityEngine;

namespace Antem0613.MatieCoreSDK
{
    public class SetCharacterYOffset : StateMachineBehaviour
    {
        // モデルのローカルの長さ（ルートのスケールを掛ける前）。キャラクターの身長に比例しないので、キャラクターごとに調整する
        public float yOffset;
        public bool useDefaultOffset;

        // 状態に入ったとき（遷移の開始時）に、オフセットを設定する、または useDefaultOffset なら外す。
        // 外すのを状態を抜けるときにすると、掴まれ・落下の状態の間や、座りから次の行動への遷移の後までオフセットが残るため。
        // アプリは遷移の時間に合わせて、オフセットを少しずつ変える
        override public void OnStateEnter(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
        {
            var host = CharacterAnimationHosts.Resolve(animator);
            if (host == null)
            {
                Debug.LogWarning("SetCharacterYOffset: character not ready");
                return;
            }

            if (useDefaultOffset)
            {
                host.ResetSitYOffset();
                return;
            }

            host.SetSitYOffset(yOffset);
        }
    }
}

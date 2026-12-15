using UnityEngine;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// 必須の状態（spec/sdk.md §2.5）に入ったことをアプリに知らせる。
    /// 状態か、サブステートマシンに付ける（サブステートマシンに付けると、その中のどの状態に入っても知らせる）。
    /// アプリは行動を変えたあと、この合図を待ってから行動を始める（歩きの移動、続ける時間の計測など）。合図がなくても、アニメーターが同じ状態にとどまり続けたら始める
    /// </summary>
    public sealed class CompanionStateSignal : StateMachineBehaviour
    {
        public CompanionAnimatorState state;

        public override void OnStateEnter(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
        {
            CharacterAnimationHosts.Resolve(animator)?.OnAnimatorStateEntered(state);
        }
    }
}

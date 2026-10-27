using System.Collections.Generic;
using UnityEngine;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// アニメーターの必須の状態の種類（spec/sdk.md §2.5）。状態の StateMachineBehaviour（<see cref="CompanionStateSignal"/>）が、
    /// どの状態に入ったかをアプリに知らせるときに使う
    /// </summary>
    public enum CompanionAnimatorState
    {
        Idle = 0,
        Walk = 1,
        Sit = 2,
        WindowSit = 3,
        Grabbed = 4,
        Falling = 5,
        Landing = 6,
    }

    /// <summary>
    /// アニメーターの StateMachineBehaviour から呼び出される、キャラクターの挙動側の窓口。
    /// StateMachineBehaviour は具体的なクラス（DesktopAgent の CompanionCharacter など）を直接参照せず、このインターフェースを介して呼ぶ。
    /// StateMachineBehaviour はコントローラーの中に保存されてバンドルに入るため、アプリと SDK で同じ GUID になるよう MatieCoreSDK に置く（spec/sdk.md §2.6）。
    /// 行動はアプリが進める。ここへの呼び出しは「遷移が済んだ」という合図で、来なくても行動は止まらない（spec/sdk.md §2.5）
    /// </summary>
    public interface ICharacterAnimationHost
    {
        /// <summary>
        /// 指定のアニメーターがこのキャラクターのものか
        /// </summary>
        bool OwnsAnimator(Animator animator);

        /// <summary>
        /// 必須の状態に入ったとき（合図）
        /// </summary>
        void OnAnimatorStateEntered(CompanionAnimatorState state);

        /// <summary>
        /// 座る状態の Y オフセットを設定する。値はモデルのローカルの長さ（ルートのスケールを掛ける前）
        /// </summary>
        void SetSitYOffset(float yOffset);

        /// <summary>
        /// 座る状態の Y オフセットをリセットする
        /// </summary>
        void ResetSitYOffset();
    }

    /// <summary>
    /// ICharacterAnimationHost の登録と、アニメーターからの解決。
    /// モデルは CompanionCharacter の子ではない（シーンのルートに生成される）ため、親をたどるだけでは見つからない。
    /// 実装側は有効な間だけ登録する。
    /// </summary>
    public static class CharacterAnimationHosts
    {
        static readonly List<ICharacterAnimationHost> s_hosts = new List<ICharacterAnimationHost>();

        public static void Register(ICharacterAnimationHost host)
        {
            if (host != null && !s_hosts.Contains(host))
            {
                s_hosts.Add(host);
            }
        }

        public static void Unregister(ICharacterAnimationHost host)
        {
            s_hosts.Remove(host);
        }

        /// <summary>
        /// アニメーターに対応するキャラクターを返す。見つからなければ null
        /// </summary>
        public static ICharacterAnimationHost Resolve(Animator animator)
        {
            if (animator != null)
            {
                var parentHost = animator.GetComponentInParent<ICharacterAnimationHost>();
                if (parentHost != null)
                {
                    return parentHost;
                }

                for (int i = 0; i < s_hosts.Count; i++)
                {
                    if (s_hosts[i].OwnsAnimator(animator))
                    {
                        return s_hosts[i];
                    }
                }
            }

            // キャラクタープロセスはキャラクターを 1 体だけ持つため、アニメーターが未確定でも唯一の登録先を使う
            return s_hosts.Count == 1 ? s_hosts[0] : null;
        }
    }
}

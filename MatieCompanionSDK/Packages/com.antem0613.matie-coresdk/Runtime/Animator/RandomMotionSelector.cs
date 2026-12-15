using UnityEngine;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// 状態の中でどの動きを再生するかを、int のパラメーターにランダムに書く（spec/sdk.md §2.5 の Index 系）。
    /// 候補 i を選んだらパラメーターに i を書く（番号の意味は状態によらない）。「とどまる」を選んだら -1 を書く。
    /// アプリはこのパラメーターを読まない
    /// </summary>
    public sealed class RandomMotionSelector : StateMachineBehaviour
    {
        public enum Timing
        {
            // 状態に入ったときに選ぶ
            OnEnter = 0,
            // ループの終わり際（normalizedTime の小数部が loopPickPoint を超えたとき）に毎回選ぶ
            OnLoop = 1,
        }

        [Tooltip("書き込む int のパラメーター")]
        public string parameterName;
        [Tooltip("候補ごとの重み。候補 i を選んだらパラメーターに i を書く")]
        public float[] weights = new float[0];
        [Tooltip("「とどまる」（-1 を書く）の重み。0 なら必ずどれかの候補を選ぶ")]
        public float stayWeight;
        [Tooltip("今のパラメーターの値と同じ候補を選ばない")]
        public bool avoidRepeat;
        public Timing timing = Timing.OnEnter;
        [Range(0f, 1f)]
        public float loopPickPoint = 0.9f;

        int _lastLoop = -1;

        public override void OnStateEnter(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
        {
            _lastLoop = -1;
            if (timing == Timing.OnEnter)
            {
                PickAndWrite(animator);
            }
        }

        public override void OnStateUpdate(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
        {
            if (timing != Timing.OnLoop) return;

            int loop = Mathf.FloorToInt(stateInfo.normalizedTime);
            float phase = stateInfo.normalizedTime - loop;
            if (phase < loopPickPoint || loop == _lastLoop) return;

            _lastLoop = loop;
            PickAndWrite(animator);
        }

        void PickAndWrite(Animator animator)
        {
            if (string.IsNullOrEmpty(parameterName)) return;

            int exclude = avoidRepeat ? animator.GetInteger(parameterName) : WeightedRandomPicker.Stay;
            animator.SetInteger(parameterName, WeightedRandomPicker.Pick(weights, stayWeight, exclude, Random.value * 0.99999f));
        }
    }
}

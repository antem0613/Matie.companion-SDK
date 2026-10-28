using System.Collections.Generic;
using Antem0613.MatieCoreSDK;
using UnityEngine;

namespace Antem0613.MatieCompanionSDK.Emulator
{
    /// <summary>
    /// アプリの AnimatorSync と同じに、決めた状態をアニメーターのパラメーターに書く。コントローラーにないパラメーターは書かない。
    /// トリガーは、発火してから TriggerLifetimeSeconds たっても使われなければ消す
    /// </summary>
    public sealed class EmulatorAnimatorSync
    {
        public const float TriggerLifetimeSeconds = 0.3f;

        readonly Animator _animator;
        readonly Dictionary<int, AnimatorControllerParameterType> _parameters = new Dictionary<int, AnimatorControllerParameterType>();
        readonly Dictionary<string, float> _pendingTriggers = new Dictionary<string, float>();

        public EmulatorAnimatorSync(Animator animator)
        {
            _animator = animator;
            foreach (var parameter in animator.parameters)
            {
                _parameters[parameter.nameHash] = parameter.type;
            }
        }

        public void SetGroundAction(EmulatorGroundAction action) => SetInt(CompanionAnimatorParameters.GroundAction, (int)action);
        public void SetIsOnWindow(bool value) => SetBool(CompanionAnimatorParameters.IsOnWindow, value);
        public void SetGrabbed(bool value) => SetBool(CompanionAnimatorParameters.IsGrabbed, value);
        public void SetFalling(bool value) => SetBool(CompanionAnimatorParameters.IsFalling, value);
        public void SetSpeaking(bool value) => SetBool(CompanionAnimatorParameters.IsSpeaking, value);
        public void SetThinking(bool value) => SetBool(CompanionAnimatorParameters.IsThinking, value);
        public void SetFacing(int facing) => SetInt(CompanionAnimatorParameters.Facing, facing);
        public void SetAgentActivity(int activity) => SetInt(CompanionAnimatorParameters.AgentActivity, activity);

        public void FireTrigger(string name)
        {
            if (!Has(name, AnimatorControllerParameterType.Trigger)) return;

            _animator.SetTrigger(name);
            _pendingTriggers[name] = Time.time + TriggerLifetimeSeconds;
        }

        /// <summary>毎フレーム呼ぶ。使われずに残っているトリガーを、時間が来たら消す</summary>
        public void UpdateTriggers()
        {
            if (_pendingTriggers.Count == 0) return;

            List<string> finished = null;
            foreach (var pair in _pendingTriggers)
            {
                bool used = !_animator.GetBool(pair.Key);
                if (!used && Time.time < pair.Value) continue;

                if (!used) _animator.ResetTrigger(pair.Key);
                (finished ??= new List<string>()).Add(pair.Key);
            }

            if (finished == null) return;
            foreach (var name in finished) _pendingTriggers.Remove(name);
        }

        /// <summary>ベースレイヤーで、指定したタグの状態を再生中か（その状態へ、またはその状態からの遷移中も含む）</summary>
        public bool IsPlayingStateWithTag(string tag)
        {
            if (_animator.GetCurrentAnimatorStateInfo(0).IsTag(tag)) return true;
            return _animator.IsInTransition(0) && _animator.GetNextAnimatorStateInfo(0).IsTag(tag);
        }

        void SetBool(string name, bool value)
        {
            if (!Has(name, AnimatorControllerParameterType.Bool) || _animator.GetBool(name) == value) return;
            _animator.SetBool(name, value);
        }

        void SetInt(string name, int value)
        {
            if (!Has(name, AnimatorControllerParameterType.Int) || _animator.GetInteger(name) == value) return;
            _animator.SetInteger(name, value);
        }

        bool Has(string name, AnimatorControllerParameterType type)
        {
            return _parameters.TryGetValue(Animator.StringToHash(name), out var actual) && actual == type;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// 揺れモノを毎フレーム動かす（アニメーションのあと、LateUpdate で）。アプリとエミュレーターがキャラクターのルートに付ける。
    /// ウィンドウの移動は <see cref="AddWindowMovement"/> で渡す。整数ピクセル単位の移動とドラッグ中のガタつきを抑えるため、なめらかにしてから使う
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public class CompanionSpringBoneRunner : MonoBehaviour
    {
        /// <summary>ウィンドウの移動をなめらかにする時定数（秒）</summary>
        public const float WindowSmoothingTime = 0.06f;

        /// <summary>
        /// 1 フレームでこれ（ルートの拡大率 1 のときのワールドの長さ）より大きく動いたら、瞬間移動として揺れにしない
        /// （別のモニターへ移したときなど）
        /// </summary>
        public const float TeleportDistance = 2f;

        CompanionSpringBoneSystem _system;
        Vector3 _pendingWindowMovement;
        Vector3 _smoothedWindowVelocity;

        public CompanionSpringBoneSystem System => _system;

        /// <summary>データから揺れモノを組み立てる。今の姿勢を初めの姿勢にする。見つからないオブジェクトは warnings に足す</summary>
        public void Initialize(CompanionSpringBoneData data, List<string> warnings = null)
        {
            _system?.RestorePose();
            _system = CompanionSpringBoneSystem.Build(transform, data, warnings);
            _pendingWindowMovement = Vector3.zero;
            _smoothedWindowVelocity = Vector3.zero;
        }

        /// <summary>キャラクターのウィンドウが動いた量（ワールドの長さ・向き。キャラクターがその向きへ動いたのと同じ）を足す</summary>
        public void AddWindowMovement(Vector3 worldDelta)
        {
            _pendingWindowMovement += worldDelta;
        }

        /// <summary>揺れを止める（キャラクターを置き直したときなど）</summary>
        public void ResetMotion()
        {
            _pendingWindowMovement = Vector3.zero;
            _smoothedWindowVelocity = Vector3.zero;
            _system?.Reset();
        }

        void LateUpdate()
        {
            if (_system == null) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            var movement = _pendingWindowMovement;
            _pendingWindowMovement = Vector3.zero;

            float scale = Mathf.Abs(transform.lossyScale.x);
            if (movement.magnitude > TeleportDistance * Mathf.Max(scale, 1e-3f))
            {
                _smoothedWindowVelocity = Vector3.zero;
                _system.Reset();
                return;
            }

            var velocity = movement / dt;
            float blend = 1f - Mathf.Exp(-dt / WindowSmoothingTime);
            _smoothedWindowVelocity = Vector3.Lerp(_smoothedWindowVelocity, velocity, blend);

            _system.Step(dt, _smoothedWindowVelocity * dt);
        }

        void OnDisable()
        {
            _system?.RestorePose();
        }
    }
}

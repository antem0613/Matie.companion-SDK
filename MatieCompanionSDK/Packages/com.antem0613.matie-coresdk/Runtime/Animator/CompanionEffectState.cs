using System;
using System.Collections.Generic;
using UnityEngine;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>状態に入った・出たときに、エフェクトをどうするか</summary>
    public enum CompanionEffectAction
    {
        None = 0,
        /// <summary>オブジェクトをアクティブにして、ParticleSystem を再生し、TrailRenderer などの出力を始める</summary>
        Play = 1,
        /// <summary>新しく出すのをやめる（出ているパーティクルは寿命まで残る）</summary>
        Stop = 2,
        /// <summary>止めて、出ているパーティクル・軌跡もすぐ消す</summary>
        StopAndClear = 3,
    }

    /// <summary>エフェクト 1 つの指定</summary>
    [Serializable]
    public class CompanionEffectEntry
    {
        /// <summary>エフェクトのオブジェクトの、キャラクターのルート（Animator のあるオブジェクト）からのパス（<see cref="CompanionObjectPath"/>）</summary>
        public string path = "";

        public CompanionEffectAction onEnter = CompanionEffectAction.Play;
        public CompanionEffectAction onExit = CompanionEffectAction.Stop;
    }

    /// <summary>
    /// アニメーターの状態に置いて、状態に入った・出たときにエフェクトを再生・停止する（DesktopAgent の spec/sdk.md §2.7）。
    /// エフェクトは Unity 標準のコンポーネント（ParticleSystem・TrailRenderer・LineRenderer など）。
    /// 状態は行動（待機・座り・歩き・掴まれ・落下・着地・発話中 など）や名前付きのトリガーで移るので、それに合わせたエフェクトになる。
    /// <para>
    /// 同じエフェクトを再生する状態どうしで移るとき、次の状態に入ってから前の状態を出るので、出るときの停止は数を数えて、
    /// 再生しているすべての状態を出たときに止める（入ったときの停止は数によらずすぐ止める）
    /// </para>
    /// </summary>
    public class CompanionEffectState : StateMachineBehaviour
    {
        public List<CompanionEffectEntry> effects = new List<CompanionEffectEntry>();

        readonly HashSet<string> _warnedPaths = new HashSet<string>();

        public override void OnStateEnter(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
        {
            foreach (var entry in effects)
            {
                if (entry == null || entry.onEnter == CompanionEffectAction.None) continue;
                var target = Resolve(animator, entry.path);
                if (target == null) continue;

                if (entry.onEnter == CompanionEffectAction.Play) CompanionEffectPlayer.Acquire(target);
                else CompanionEffectPlayer.ForceStop(target, entry.onEnter == CompanionEffectAction.StopAndClear);
            }
        }

        public override void OnStateExit(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
        {
            foreach (var entry in effects)
            {
                if (entry == null || entry.onExit == CompanionEffectAction.None) continue;
                var target = Resolve(animator, entry.path);
                if (target == null) continue;

                if (entry.onExit == CompanionEffectAction.Play) CompanionEffectPlayer.Acquire(target);
                else CompanionEffectPlayer.Release(target, entry.onExit == CompanionEffectAction.StopAndClear);
            }
        }

        GameObject Resolve(Animator animator, string path)
        {
            var target = CompanionObjectPath.Find(animator.transform, path);
            if (target == null && _warnedPaths.Add(path ?? ""))
            {
                Debug.LogWarning($"CompanionEffectState: effect '{path}' was not found under '{animator.name}'");
            }
            return target != null ? target.gameObject : null;
        }

        /// <summary>
        /// エフェクトの指定を確かめる（エクスポート時）。キャラクターの中に見つからなければ SDK-WARN-021、
        /// 最初から再生されるもの（アクティブで、Play On Awake の ParticleSystem がある）は SDK-WARN-022
        /// </summary>
        public static void CollectIssues(IEnumerable<CompanionEffectState> states, Transform root, List<CharacterPackageIssue> issues)
        {
            var checkedPaths = new HashSet<string>();
            foreach (var state in states)
            {
                if (state == null || state.effects == null) continue;
                foreach (var entry in state.effects)
                {
                    if (entry == null || !checkedPaths.Add(entry.path ?? "")) continue;

                    var target = CompanionObjectPath.Find(root, entry.path);
                    if (target == null)
                    {
                        issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.WarnEffectNotFound, entry.path, isError: false));
                        continue;
                    }

                    if (CompanionEffectPlayer.PlaysOnAwake(target.gameObject))
                    {
                        issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.WarnEffectPlaysOnAwake, entry.path, isError: false));
                    }
                }
            }
        }
    }

    /// <summary>エフェクトのオブジェクトの再生・停止（<see cref="CompanionEffectState"/> が使う）</summary>
    public static class CompanionEffectPlayer
    {
        /// <summary>オブジェクトごとの、再生を頼んでいる状態の数</summary>
        static readonly Dictionary<GameObject, int> Requests = new Dictionary<GameObject, int>();

        /// <summary>再生を頼んでいる数（テスト用）</summary>
        public static int GetRequestCount(GameObject target) => target != null && Requests.TryGetValue(target, out int count) ? count : 0;

        /// <summary>再生を頼む。頼んでいるものがなかったら再生する</summary>
        public static void Acquire(GameObject target)
        {
            if (target == null) return;
            RemoveDestroyed();

            Requests.TryGetValue(target, out int count);
            Requests[target] = count + 1;
            if (count == 0) Play(target);
        }

        /// <summary>再生の頼みを取り下げる。頼んでいるものがなくなったら止める</summary>
        public static void Release(GameObject target, bool clear)
        {
            if (target == null) return;

            Requests.TryGetValue(target, out int count);
            if (count > 1)
            {
                Requests[target] = count - 1;
                return;
            }

            Requests.Remove(target);
            Stop(target, clear);
        }

        /// <summary>頼んでいる数によらず止める</summary>
        public static void ForceStop(GameObject target, bool clear)
        {
            if (target == null) return;
            Requests.Remove(target);
            Stop(target, clear);
        }

        public static void Play(GameObject target)
        {
            if (!target.activeSelf) target.SetActive(true);

            foreach (var particle in target.GetComponentsInChildren<ParticleSystem>(true))
            {
                particle.Play(false);
            }
            foreach (var trail in target.GetComponentsInChildren<TrailRenderer>(true))
            {
                trail.Clear();
                trail.emitting = true;
            }
        }

        public static void Stop(GameObject target, bool clear)
        {
            var mode = clear ? ParticleSystemStopBehavior.StopEmittingAndClear : ParticleSystemStopBehavior.StopEmitting;
            foreach (var particle in target.GetComponentsInChildren<ParticleSystem>(true))
            {
                particle.Stop(false, mode);
            }
            foreach (var trail in target.GetComponentsInChildren<TrailRenderer>(true))
            {
                trail.emitting = false;
                if (clear) trail.Clear();
            }
        }

        /// <summary>最初から再生されるか（アクティブで、Play On Awake の ParticleSystem がある）</summary>
        public static bool PlaysOnAwake(GameObject target)
        {
            if (target == null || !target.activeSelf) return false;
            foreach (var particle in target.GetComponentsInChildren<ParticleSystem>(false))
            {
                if (particle.main.playOnAwake) return true;
            }
            return false;
        }

        static void RemoveDestroyed()
        {
            List<GameObject> destroyed = null;
            foreach (var key in Requests.Keys)
            {
                if (key == null) (destroyed ??= new List<GameObject>()).Add(key);
            }
            if (destroyed == null) return;
            foreach (var key in destroyed) Requests.Remove(key);
        }
    }
}

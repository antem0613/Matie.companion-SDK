using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Antem0613.MatieCoreSDK.Editor
{
    /// <summary>
    /// キャラクターのコントローラーを組み立てる（DesktopAgent の既定のコントローラーと、SDK のマージで共通。spec/sdk.md §2.5）。
    /// 必須の状態（<see cref="CompanionAnimatorState"/>）ごとにサブステートマシンを作り、中身（<see cref="CompanionStateContent"/>）を差し込む。
    /// ルートには状態を置かず、サブステートマシンを抜けたら、パラメーターで次の状態に振り分ける。
    /// どのサブステートマシンにも、合図（<see cref="CompanionStateSignal"/>）を付ける。歩きの中の状態には、タグ Walk を付ける
    /// </summary>
    public static class CompanionControllerBuilder
    {
        public const float DefaultBlend = 0.25f;

        /// <summary>サブステートマシンの名前（状態の種類の名前と同じ）</summary>
        public static string MachineName(CompanionAnimatorState slot) => slot.ToString();

        static readonly CompanionAnimatorState[] Slots =
        {
            CompanionAnimatorState.Idle, CompanionAnimatorState.Walk, CompanionAnimatorState.Sit, CompanionAnimatorState.WindowSit,
            CompanionAnimatorState.Grabbed, CompanionAnimatorState.Falling, CompanionAnimatorState.Landing,
        };

        public sealed class Settings
        {
            /// <summary>既定の中身のクリップを名前で探す（見つからなければ null。その状態は動きのない状態になる）</summary>
            public Func<string, AnimationClip> FindClip = _ => null;

            /// <summary>状態ごとの中身。入っていない状態は既定の中身（<see cref="CompanionStateContent.Default"/>）</summary>
            public Dictionary<CompanionAnimatorState, CompanionStateContent> Contents = new Dictionary<CompanionAnimatorState, CompanionStateContent>();

            /// <summary>レイヤーの枠ごとの中身。入っていない枠のレイヤーは作らない</summary>
            public Dictionary<CompanionLayerSlot, CompanionLayerContent> Layers = new Dictionary<CompanionLayerSlot, CompanionLayerContent>();

            /// <summary>
            /// 感情（<see cref="CompanionEmotions"/> の名前）ごとの表情のクリップ（spec/sdk.md §2.8）。1 つでもあれば、いちばん上に表情のレイヤー
            /// （<see cref="CompanionAnimatorParameters.EmotionLayer"/>）を作る
            /// </summary>
            public Dictionary<string, AnimationClip> EmotionClips = new Dictionary<string, AnimationClip>();
        }

        public sealed class Result
        {
            public AnimatorController Controller;
            /// <summary>見つからなかったクリップの名前（既定の中身）</summary>
            public readonly List<string> MissingClips = new List<string>();
            /// <summary>作者の中身を差し込むときの問題（spec/sdk.md §3 の SDK-ANIM-*・SDK-WARN-*）。エラーがあればエクスポートしない</summary>
            public readonly List<CharacterPackageIssue> Issues = new List<CharacterPackageIssue>();

            /// <summary>問題を文字列にしたもの（ログ向け）</summary>
            public IEnumerable<string> Warnings
            {
                get
                {
                    foreach (var issue in Issues) yield return issue.ToString();
                }
            }

            public bool HasErrors => Issues.Exists(i => i.isError);
        }

        /// <summary>
        /// assetPath にコントローラーを作る（すでにあれば消して作り直す）
        /// </summary>
        public static Result Build(string assetPath, Settings settings)
        {
            settings ??= new Settings();
            var result = new Result();

            AssetDatabase.DeleteAsset(assetPath);
            var controller = AnimatorController.CreateAnimatorControllerAtPath(assetPath);
            result.Controller = controller;
            AddReservedParameters(controller);

            var root = controller.layers[0].stateMachine;
            root.anyStatePosition = new Vector3(-300f, -100f);
            root.entryPosition = new Vector3(-300f, 200f);
            root.exitPosition = new Vector3(900f, 200f);

            var machines = new Dictionary<CompanionAnimatorState, AnimatorStateMachine>();
            var preSelectors = new List<RandomMotionSelectorSettings>();
            for (int i = 0; i < Slots.Length; i++)
            {
                var slot = Slots[i];
                var machine = root.AddStateMachine(MachineName(slot), new Vector3(300f, i * 100f));
                machines[slot] = machine;

                if (!settings.Contents.TryGetValue(slot, out var content) || content == null)
                {
                    content = CompanionStateContent.Default;
                }

                var context = new Context(controller, slot, settings.FindClip, result, preSelectors);
                content.Build(context, machine);

                machine.AddStateMachineBehaviour<CompanionStateSignal>().state = slot;
                if (slot == CompanionAnimatorState.Walk)
                {
                    TagAllStates(machine, CompanionAnimatorParameters.WalkStateTag, result);
                }

                //座りのオフセットは、待機・歩き・掴まれ・落下に入ったら外す
                if (slot == CompanionAnimatorState.Idle || slot == CompanionAnimatorState.Walk
                    || slot == CompanionAnimatorState.Grabbed || slot == CompanionAnimatorState.Falling)
                {
                    machine.AddStateMachineBehaviour<SetCharacterYOffset>().useDefaultOffset = true;
                }
            }

            //中身が Entry で振り分けるための値を、入る前の状態で選んでおく（既定の座りの系統など）
            foreach (var selector in preSelectors)
            {
                foreach (var slot in Slots)
                {
                    if (selector.ExceptSlots.Contains(slot)) continue;
                    selector.ApplyTo(machines[slot].AddStateMachineBehaviour<RandomMotionSelector>());
                }
            }

            AddRouting(root, machines);
            if (machines[CompanionAnimatorState.Idle].defaultState != null)
            {
                root.defaultState = machines[CompanionAnimatorState.Idle].defaultState;
            }

            //レイヤーは、ベース → ジェスチャー → 表情の順に重ねる
            foreach (var slot in CompanionLayerContent.Order)
            {
                if (settings.Layers.TryGetValue(slot, out var layer) && layer != null)
                {
                    layer.Build(controller, slot, issue => result.Issues.Add(WithSlot(issue, slot.ToString())));
                }
            }

            //感情の表情は、いちばん上に重ねる
            AddEmotionLayer(controller, settings.EmotionClips, result);

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            return result;
        }

        /// <summary>
        /// 感情の表情のレイヤーを足す（spec/sdk.md §2.8）。上書き（Override）・既定の重み 0・アバターマスクなし。
        /// 状態 1 つに Direct ブレンドツリーを置き、感情ごとのクリップを、その感情のパラメーター（<see cref="CompanionAnimatorParameters.EmotionParameter"/>）の割合で混ぜる。
        /// 重みとパラメーターはアプリが決める（<see cref="CompanionFaceRunner.ComputeEmotionWeights"/>）。
        /// クリップはループ再生するので、ループしないクリップはループするようにした複製をコントローラーに入れて使う
        /// </summary>
        static void AddEmotionLayer(AnimatorController controller, Dictionary<string, AnimationClip> clips, Result result)
        {
            //パラメーターは予約名なので、クリップがなくても足す
            var entries = new List<(string parameter, AnimationClip clip)>();
            foreach (var emotion in CompanionEmotions.All)
            {
                string parameter = CompanionAnimatorParameters.EmotionParameter(emotion);
                if (!AddParameter(controller, parameter, AnimatorControllerParameterType.Float, issue => result.Issues.Add(issue))) continue;
                if (clips == null || !clips.TryGetValue(emotion, out var clip) || clip == null) continue;
                entries.Add((parameter, Looping(controller, clip)));
            }
            if (entries.Count == 0) return;

            //AddLayer(string) はステートマシンをアセットに保存しないため、自分で作って足す
            var machine = new AnimatorStateMachine { name = CompanionAnimatorParameters.EmotionLayer, hideFlags = HideFlags.HideInHierarchy };
            if (AssetDatabase.Contains(controller)) AssetDatabase.AddObjectToAsset(machine, controller);
            controller.AddLayer(new AnimatorControllerLayer
            {
                name = CompanionAnimatorParameters.EmotionLayer,
                stateMachine = machine,
                blendingMode = AnimatorLayerBlendingMode.Override,
                defaultWeight = 0f,
            });

            var tree = new BlendTree
            {
                name = CompanionAnimatorParameters.EmotionLayer,
                blendType = BlendTreeType.Direct,
                hideFlags = HideFlags.HideInHierarchy,
            };
            if (AssetDatabase.Contains(controller)) AssetDatabase.AddObjectToAsset(tree, controller);
            var children = new ChildMotion[entries.Count];
            for (int i = 0; i < entries.Count; i++)
            {
                children[i] = new ChildMotion { motion = entries[i].clip, directBlendParameter = entries[i].parameter, timeScale = 1f };
            }
            tree.children = children;

            var state = machine.AddState(CompanionAnimatorParameters.EmotionLayer, new Vector3(300f, 0f));
            state.motion = tree;
            state.writeDefaultValues = true;
            machine.defaultState = state;
        }

        /// <summary>ループするクリップならそのまま、しないなら、ループするようにした複製をコントローラーに入れて返す</summary>
        static AnimationClip Looping(AnimatorController controller, AnimationClip clip)
        {
            var clipSettings = AnimationUtility.GetAnimationClipSettings(clip);
            if (clipSettings.loopTime) return clip;

            var copy = UnityEngine.Object.Instantiate(clip);
            copy.name = clip.name + " (Loop)";
            clipSettings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(copy, clipSettings);
            if (AssetDatabase.Contains(controller)) AssetDatabase.AddObjectToAsset(copy, controller);
            return copy;
        }

        /// <summary>
        /// パラメーターを足す。同じ名前で同じ型のものがあれば足さない（作者が予約名のパラメーターを条件に使うのはよい）。
        /// 型の違う同じ名前は足さずに警告する
        /// </summary>
        internal static bool AddParameter(AnimatorController controller, string name, AnimatorControllerParameterType type, Action<CharacterPackageIssue> report)
        {
            foreach (var existing in controller.parameters)
            {
                if (existing.name != name) continue;
                if (existing.type == type) return true;

                report(CompanionAnimatorParameters.IsReserved(name)
                    ? new CharacterPackageIssue(CharacterPackageErrorCodes.AnimReservedParameterType,
                        $"The parameter '{name}' is reserved by the app as {existing.type} and was not added as {type}.")
                    : new CharacterPackageIssue(CharacterPackageErrorCodes.WarnParameterTypeConflict,
                        $"The parameter '{name}' already exists as {existing.type} and was not added as {type}.", isError: false));
                return false;
            }

            controller.AddParameter(name, type);
            return true;
        }

        static CharacterPackageIssue WithSlot(CharacterPackageIssue issue, string slot) =>
            new CharacterPackageIssue(issue.code, $"[{slot}] {issue.detail}", issue.isError);

        static void AddReservedParameters(AnimatorController controller)
        {
            controller.AddParameter(CompanionAnimatorParameters.GroundAction, AnimatorControllerParameterType.Int);
            controller.AddParameter(CompanionAnimatorParameters.IsOnWindow, AnimatorControllerParameterType.Bool);
            controller.AddParameter(CompanionAnimatorParameters.IsGrabbed, AnimatorControllerParameterType.Bool);
            controller.AddParameter(CompanionAnimatorParameters.IsFalling, AnimatorControllerParameterType.Bool);
            controller.AddParameter(CompanionAnimatorParameters.IsSpeaking, AnimatorControllerParameterType.Bool);
            controller.AddParameter(CompanionAnimatorParameters.IsThinking, AnimatorControllerParameterType.Bool);
            controller.AddParameter(CompanionAnimatorParameters.Facing, AnimatorControllerParameterType.Int);
            controller.AddParameter(CompanionAnimatorParameters.AgentActivity, AnimatorControllerParameterType.Int);
            controller.AddParameter(CompanionAnimatorParameters.OnClicked, AnimatorControllerParameterType.Trigger);
            controller.AddParameter(CompanionAnimatorParameters.OnTalkedTo, AnimatorControllerParameterType.Trigger);
            controller.AddParameter(CompanionAnimatorParameters.OnLanded, AnimatorControllerParameterType.Trigger);
            controller.AddParameter(CompanionAnimatorParameters.OnSpawned, AnimatorControllerParameterType.Trigger);
        }

        /// <summary>
        /// Entry と、各サブステートマシンを抜けた後の行き先。
        /// サブステートマシンの Exit は親の Entry の振り分けを使わず親の既定の状態に入るため、抜けた後の行き先はすべて明示する
        /// </summary>
        static void AddRouting(AnimatorStateMachine root, Dictionary<CompanionAnimatorState, AnimatorStateMachine> machines)
        {
            var grabbed = machines[CompanionAnimatorState.Grabbed];
            var falling = machines[CompanionAnimatorState.Falling];
            var landing = machines[CompanionAnimatorState.Landing];

            foreach (var (destination, conditions) in GroundRoutes(machines))
            {
                var entry = root.AddEntryTransition(destination);
                foreach (var c in conditions) entry.AddCondition(c.mode, c.threshold, c.parameter);
            }

            foreach (var slot in Slots)
            {
                var source = machines[slot];
                bool airborne = slot == CompanionAnimatorState.Grabbed || slot == CompanionAnimatorState.Falling;
                foreach (var (destination, conditions) in GroundRoutes(machines))
                {
                    //掴まれ・落下を抜けたら、地面の行動の前に必ず着地する
                    if (airborne && destination != grabbed && destination != falling) continue;

                    var transition = root.AddStateMachineTransition(source, destination);
                    foreach (var c in conditions) transition.AddCondition(c.mode, c.threshold, c.parameter);
                }

                //どれにも当たらなければ、掴まれ・落下からは着地、それ以外からは待機へ
                root.AddStateMachineTransition(source, airborne ? landing : machines[CompanionAnimatorState.Idle]);
            }
        }

        /// <summary>
        /// 振り分けの順（先に当たったものへ）: 掴まれ → 落下 → ウィンドウの上 → GroundAction の行動
        /// </summary>
        static IEnumerable<(AnimatorStateMachine, AnimatorCondition[])> GroundRoutes(Dictionary<CompanionAnimatorState, AnimatorStateMachine> machines)
        {
            yield return (machines[CompanionAnimatorState.Grabbed], new[] { If(CompanionAnimatorParameters.IsGrabbed) });
            yield return (machines[CompanionAnimatorState.Falling], new[] { If(CompanionAnimatorParameters.IsFalling) });
            yield return (machines[CompanionAnimatorState.WindowSit], new[] { If(CompanionAnimatorParameters.IsOnWindow) });
            yield return (machines[CompanionAnimatorState.Idle], new[] { GroundActionIs(CompanionAnimatorParameters.GroundActionIdle), IfNot(CompanionAnimatorParameters.IsOnWindow) });
            yield return (machines[CompanionAnimatorState.Walk], new[] { GroundActionIs(CompanionAnimatorParameters.GroundActionWalk), IfNot(CompanionAnimatorParameters.IsOnWindow) });
            yield return (machines[CompanionAnimatorState.Sit], new[] { GroundActionIs(CompanionAnimatorParameters.GroundActionSit), IfNot(CompanionAnimatorParameters.IsOnWindow) });
        }

        static void TagAllStates(AnimatorStateMachine machine, string tag, Result result)
        {
            foreach (var child in machine.states)
            {
                if (!string.IsNullOrEmpty(child.state.tag) && child.state.tag != tag)
                {
                    result.Issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.WarnWalkTagReplaced,
                        $"The tag '{child.state.tag}' of the walk state '{child.state.name}' was replaced with '{tag}'.", isError: false));
                }
                child.state.tag = tag;
            }

            foreach (var child in machine.stateMachines)
            {
                TagAllStates(child.stateMachine, tag, result);
            }
        }

        internal static AnimatorCondition If(string parameter) => new AnimatorCondition { mode = AnimatorConditionMode.If, parameter = parameter };
        internal static AnimatorCondition IfNot(string parameter) => new AnimatorCondition { mode = AnimatorConditionMode.IfNot, parameter = parameter };
        internal static AnimatorCondition GroundActionIs(int value) => new AnimatorCondition { mode = AnimatorConditionMode.Equals, threshold = value, parameter = CompanionAnimatorParameters.GroundAction };
        internal static AnimatorCondition GroundActionIsNot(int value) => new AnimatorCondition { mode = AnimatorConditionMode.NotEqual, threshold = value, parameter = CompanionAnimatorParameters.GroundAction };

        /// <summary>
        /// 中身を作るときに使う。状態の種類ごとの「抜ける」条件を持つ
        /// </summary>
        public sealed class Context
        {
            readonly Func<string, AnimationClip> _findClip;
            readonly Result _result;
            readonly List<RandomMotionSelectorSettings> _preSelectors;

            public AnimatorController Controller { get; }
            public CompanionAnimatorState Slot { get; }

            internal Context(AnimatorController controller, CompanionAnimatorState slot, Func<string, AnimationClip> findClip, Result result,
                List<RandomMotionSelectorSettings> preSelectors)
            {
                Controller = controller;
                Slot = slot;
                _findClip = findClip ?? (_ => null);
                _result = result;
                _preSelectors = preSelectors;
            }

            /// <summary>問題を記録する（状態の種類の名前を補足の先頭に付ける）</summary>
            public void Report(CharacterPackageIssue issue) => _result.Issues.Add(WithSlot(issue, Slot.ToString()));

            /// <summary>
            /// 行動が変わった（この状態の種類から次へ移る）ときの条件。どれか 1 つで抜ける。着地にはない（動きが終わったら抜ける）
            /// </summary>
            public AnimatorCondition[][] ActionChangedConditions
            {
                get
                {
                    switch (Slot)
                    {
                        case CompanionAnimatorState.Idle: return new[] { new[] { GroundActionIsNot(CompanionAnimatorParameters.GroundActionIdle) } };
                        case CompanionAnimatorState.Walk: return new[] { new[] { GroundActionIsNot(CompanionAnimatorParameters.GroundActionWalk) } };
                        case CompanionAnimatorState.Sit: return new[] { new[] { GroundActionIsNot(CompanionAnimatorParameters.GroundActionSit) } };
                        case CompanionAnimatorState.WindowSit: return new[] { new[] { IfNot(CompanionAnimatorParameters.IsOnWindow) } };
                        case CompanionAnimatorState.Grabbed: return new[] { new[] { IfNot(CompanionAnimatorParameters.IsGrabbed) } };
                        case CompanionAnimatorState.Falling: return new[] { new[] { IfNot(CompanionAnimatorParameters.IsFalling) } };
                        default: return new AnimatorCondition[0][];
                    }
                }
            }

            /// <summary>
            /// 割り込み（掴まれた・落ちた）の条件。終わりの動きを待たずにすぐ抜ける
            /// </summary>
            public AnimatorCondition[][] InterruptConditions
            {
                get
                {
                    switch (Slot)
                    {
                        case CompanionAnimatorState.Grabbed: return new AnimatorCondition[0][];
                        case CompanionAnimatorState.Falling: return new[] { new[] { If(CompanionAnimatorParameters.IsGrabbed) } };
                        default: return new[] { new[] { If(CompanionAnimatorParameters.IsGrabbed) }, new[] { If(CompanionAnimatorParameters.IsFalling) } };
                    }
                }
            }

            /// <summary>
            /// 間に挟まったループの動きが、行動が変わったときに抜ける終了時間（1 周の終わり近く。1 未満なので周ごとに調べられる）
            /// </summary>
            public const float LoopLeaveExitTime = 0.9f;

            /// <summary>
            /// 状態に、抜ける遷移を足す。行動が変わったら endState へ（null なら Exit へ）、割り込みならすぐ Exit へ。
            /// actionExitTime を渡すと、行動が変わったときは、その終了時間まで待って抜ける（間に挟まったループを最低 1 周は再生するため）
            /// </summary>
            public void AddLeaveTransitions(AnimatorState from, AnimatorState endState, float duration = DefaultBlend, float? actionExitTime = null)
            {
                AddInterruptTransitions(from, duration);

                foreach (var conditions in ActionChangedConditions)
                {
                    AddConditions(AddTransition(from, endState, actionExitTime, duration), conditions);
                }
            }

            /// <summary>
            /// 状態に、割り込み（掴まれた・落ちた）ですぐ Exit へ抜ける遷移だけを足す。行動が変わっても抜けない
            /// （ループの前の動き。そのまま次のループへ進み、ループを 1 周再生してから抜ける）
            /// </summary>
            public void AddInterruptTransitions(AnimatorState from, float duration = DefaultBlend)
            {
                foreach (var conditions in InterruptConditions)
                {
                    AddConditions(AddTransition(from, null, null, Mathf.Min(duration, 0.1f)), conditions);
                }
            }

            /// <summary>
            /// 終わりの状態に、割り込みと、動きが終わったら Exit へ抜ける遷移を足す
            /// </summary>
            public void AddEndStateTransitions(AnimatorState endState, float exitTime = 0.9f)
            {
                foreach (var conditions in InterruptConditions)
                {
                    AddConditions(AddTransition(endState, null, null, 0.1f), conditions);
                }

                AddTransition(endState, null, exitTime);
            }

            /// <summary>
            /// 遷移を足す。to が null なら Exit へ。exitTime が null なら終了時間なし（条件だけで遷移する）
            /// </summary>
            public AnimatorStateTransition AddTransition(AnimatorState from, AnimatorState to, float? exitTime, float duration = DefaultBlend)
            {
                var transition = to != null ? from.AddTransition(to) : from.AddExitTransition();
                transition.hasExitTime = exitTime.HasValue;
                transition.exitTime = exitTime ?? 0f;
                transition.hasFixedDuration = true;
                transition.duration = duration;
                return transition;
            }

            public static void AddConditions(AnimatorStateTransition transition, AnimatorCondition[] conditions)
            {
                foreach (var c in conditions) transition.AddCondition(c.mode, c.threshold, c.parameter);
            }

            /// <summary>
            /// クリップを名前で探して状態を作る。見つからなければ動きのない状態を作り、見つからなかったことを記録する
            /// </summary>
            public AnimatorState AddClipState(AnimatorStateMachine machine, string name, string clipName, Vector3 position)
            {
                var state = machine.AddState(name, position);
                state.writeDefaultValues = true;
                var clip = string.IsNullOrEmpty(clipName) ? null : _findClip(clipName);
                if (clip != null)
                {
                    state.motion = clip;
                } else
                {
                    RecordMissingClip(clipName);
                }

                return state;
            }

            public bool HasClip(string clipName)
            {
                if (string.IsNullOrEmpty(clipName)) return false;
                if (_findClip(clipName) != null) return true;

                RecordMissingClip(clipName);
                return false;
            }

            public void RecordMissingClip(string clipName)
            {
                if (!string.IsNullOrEmpty(clipName) && !_result.MissingClips.Contains(clipName)) _result.MissingClips.Add(clipName);
            }

            /// <summary>
            /// パラメーターを足す。同じ名前で同じ型のものがあれば足さない（作者が予約名のパラメーターを条件に使うのはよい）。
            /// 型の違う同じ名前は足さずに警告する
            /// </summary>
            public bool AddParameter(string name, AnimatorControllerParameterType type)
            {
                return CompanionControllerBuilder.AddParameter(Controller, name, type, Report);
            }

            /// <summary>
            /// 中身の Entry で振り分けるための値を、ほかの状態の種類にいる間に選んでおく（exceptSlots には付けない）
            /// </summary>
            public void RequirePreSelector(string parameter, float[] weights, params CompanionAnimatorState[] exceptSlots)
            {
                foreach (var existing in _preSelectors)
                {
                    if (existing.Parameter == parameter) return;
                }

                AddParameter(parameter, AnimatorControllerParameterType.Int);
                _preSelectors.Add(new RandomMotionSelectorSettings(parameter, weights, exceptSlots));
            }
        }

        internal sealed class RandomMotionSelectorSettings
        {
            public readonly string Parameter;
            public readonly float[] Weights;
            public readonly HashSet<CompanionAnimatorState> ExceptSlots;

            public RandomMotionSelectorSettings(string parameter, float[] weights, CompanionAnimatorState[] exceptSlots)
            {
                Parameter = parameter;
                Weights = weights;
                ExceptSlots = new HashSet<CompanionAnimatorState>(exceptSlots ?? new CompanionAnimatorState[0]);
            }

            public void ApplyTo(RandomMotionSelector selector)
            {
                selector.parameterName = Parameter;
                selector.weights = (float[])Weights.Clone();
            }
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEditor.Animations;
using UnityEngine;

namespace Antem0613.MatieCoreSDK.Editor
{
    /// <summary>
    /// 必須の状態のサブステートマシンに入れる中身。既定の中身（<see cref="Default"/>）か、作者のコントローラー（<see cref="FromController"/>）
    /// </summary>
    public abstract class CompanionStateContent
    {
        /// <summary>既定の中身（<see cref="CompanionDefaultMotions"/> のクリップで作る）</summary>
        public static CompanionStateContent Default { get; } = new DefaultContent();

        /// <summary>
        /// 作者のコントローラーのベースレイヤーの中身を差し込む。抜ける遷移は SDK が足す（spec/sdk.md §2.5）。
        /// <see cref="CompanionEndState"/> を付けた状態は終わりの状態になる。作者がそこへ引いた遷移は、行動が変わったときの遷移になる
        /// </summary>
        public static CompanionStateContent FromController(AnimatorController source)
        {
            return new ControllerContent(source);
        }

        /// <summary>machine（空のサブステートマシン）に中身を作り、既定の状態を設定する</summary>
        internal abstract void Build(CompanionControllerBuilder.Context context, AnimatorStateMachine machine);

        /// <summary>
        /// 終わりの状態の印を取り除く。印は組み立てにだけ使い、アプリに入っていない版の SDK でも読めるよう、コントローラーには残さない
        /// </summary>
        internal static void RemoveEndStateMarkers(AnimatorState state)
        {
            var behaviours = state.behaviours;
            if (!Array.Exists(behaviours, b => b is CompanionEndState)) return;

            state.behaviours = Array.FindAll(behaviours, b => !(b is CompanionEndState));
            foreach (var marker in behaviours)
            {
                if (marker is CompanionEndState) UnityEngine.Object.DestroyImmediate(marker, true);
            }
        }

        sealed class DefaultContent : CompanionStateContent
        {
            internal override void Build(CompanionControllerBuilder.Context context, AnimatorStateMachine machine)
            {
                switch (context.Slot)
                {
                    case CompanionAnimatorState.Idle:
                        BuildIdle(context, machine);
                        break;
                    case CompanionAnimatorState.Walk:
                        BuildLoop(context, machine, CompanionDefaultMotions.Walk);
                        break;
                    case CompanionAnimatorState.Sit:
                    case CompanionAnimatorState.WindowSit:
                        BuildSit(context, machine);
                        break;
                    case CompanionAnimatorState.Grabbed:
                        BuildHold(context, machine, CompanionDefaultMotions.Grabbed);
                        break;
                    case CompanionAnimatorState.Falling:
                        BuildLoop(context, machine, CompanionDefaultMotions.Falling);
                        break;
                    case CompanionAnimatorState.Landing:
                        BuildLanding(context, machine);
                        break;
                }
            }

            /// <summary>
            /// 待機。Hub で次の動きを選び、選んだ動きを 1 回再生して Hub に戻る
            /// </summary>
            static void BuildIdle(CompanionControllerBuilder.Context context, AnimatorStateMachine machine)
            {
                var hub = context.AddClipState(machine, "Hub", CompanionDefaultMotions.IdleHub, new Vector3(300f, 0f));
                machine.defaultState = hub;

                var clips = new List<string>();
                foreach (var name in CompanionDefaultMotions.Idles)
                {
                    if (context.HasClip(name)) clips.Add(name);
                    else context.RecordMissingClip(name);
                }

                context.AddLeaveTransitions(hub, null);
                if (clips.Count > 0)
                {
                    context.AddParameter(CompanionDefaultMotions.IdleIndex, AnimatorControllerParameterType.Int);
                    AddSelector(hub, CompanionDefaultMotions.IdleIndex, Ones(clips.Count), stayWeight: 0f, avoidRepeat: true);
                }

                for (int i = 0; i < clips.Count; i++)
                {
                    var state = context.AddClipState(machine, clips[i], clips[i], new Vector3(600f, i * 50f));
                    context.AddTransition(hub, state, 0.75f).AddCondition(AnimatorConditionMode.Equals, i, CompanionDefaultMotions.IdleIndex);
                    context.AddLeaveTransitions(state, null);
                    context.AddTransition(state, hub, 0.9f);
                }

                //動きがなければ Hub を繰り返す
                context.AddTransition(hub, hub, 1f, 0f);
            }

            /// <summary>
            /// 1 つのクリップを繰り返す（クリップがループしなくても、終わったら最初から再生する）
            /// </summary>
            static void BuildLoop(CompanionControllerBuilder.Context context, AnimatorStateMachine machine, string clipName)
            {
                var state = context.AddClipState(machine, clipName ?? context.Slot.ToString(), clipName, new Vector3(300f, 0f));
                machine.defaultState = state;
                context.AddLeaveTransitions(state, null);
                context.AddTransition(state, state, 1f, 0f);
            }

            /// <summary>
            /// 1 つのクリップを再生して最後のポーズを保つ
            /// </summary>
            static void BuildHold(CompanionControllerBuilder.Context context, AnimatorStateMachine machine, string clipName)
            {
                var state = context.AddClipState(machine, clipName ?? context.Slot.ToString(), clipName, new Vector3(300f, 0f));
                machine.defaultState = state;
                context.AddLeaveTransitions(state, null);
            }

            static void BuildLanding(CompanionControllerBuilder.Context context, AnimatorStateMachine machine)
            {
                var state = context.AddClipState(machine, CompanionDefaultMotions.Landing ?? "Landing", CompanionDefaultMotions.Landing, new Vector3(300f, 0f));
                machine.defaultState = state;
                context.AddLeaveTransitions(state, null);
                context.AddTransition(state, null, 0.75f);
            }

            /// <summary>
            /// 座り（地面・ウィンドウの上）。系統を SitStyleIndex で選び（座りに入る前に選んでおく）、系統の中の動きを SitMotionIndex で選ぶ。
            /// 行動が変わったら、系統の立つ動きを再生して抜ける
            /// </summary>
            static void BuildSit(CompanionControllerBuilder.Context context, AnimatorStateMachine machine)
            {
                var styles = CompanionDefaultMotions.SitStyles;
                var weights = new float[styles.Length];
                for (int i = 0; i < styles.Length; i++) weights[i] = styles[i].Weight;
                context.RequirePreSelector(CompanionDefaultMotions.SitStyleIndex, weights, CompanionAnimatorState.Sit, CompanionAnimatorState.WindowSit);

                AnimatorState defaultState = null;
                for (int s = 0; s < styles.Length; s++)
                {
                    var style = styles[s];
                    float y = s * 300f;
                    var hub = context.AddClipState(machine, style.Name + "/Hub", style.HubClip, new Vector3(600f, y));
                    var enter = context.HasClip(style.EnterClip) ? context.AddClipState(machine, style.Name + "/Enter", style.EnterClip, new Vector3(300f, y)) : null;
                    var exit = context.HasClip(style.ExitClip) ? context.AddClipState(machine, style.Name + "/Exit", style.ExitClip, new Vector3(1200f, y)) : null;
                    var first = enter ?? hub;
                    //座り始めと立つ動きの間に Hub のループが挟まるなら、行動が変わっても Hub を 1 周再生してから立つ
                    bool hubBetween = enter != null && hub.motion != null;

                    if (enter != null)
                    {
                        if (hubBetween) context.AddInterruptTransitions(enter);
                        else context.AddLeaveTransitions(enter, exit);
                        context.AddTransition(enter, hub, 0.9f);
                    }
                    if (style.YOffset.HasValue)
                    {
                        first.AddStateMachineBehaviour<SetCharacterYOffset>().yOffset = style.YOffset.Value;
                    }
                    if (exit != null)
                    {
                        exit.AddStateMachineBehaviour<SetCharacterYOffset>().useDefaultOffset = true;
                        context.AddEndStateTransitions(exit);
                    }

                    machine.AddEntryTransition(first).AddCondition(AnimatorConditionMode.Equals, s, CompanionDefaultMotions.SitStyleIndex);
                    defaultState ??= first;

                    //Hub の動きの選び直し（終了時間 0.9）より先に調べるよう、抜ける遷移を先に足す
                    context.AddLeaveTransitions(hub, exit, actionExitTime: hubBetween ? CompanionControllerBuilder.Context.LoopLeaveExitTime : (float?)null);

                    var motions = new List<string>();
                    foreach (var motion in style.Motions)
                    {
                        if (context.HasClip(motion + "_Start") && context.HasClip(motion + "_Loop") && context.HasClip(motion + "_End")) motions.Add(motion);
                    }

                    if (motions.Count > 0)
                    {
                        context.AddParameter(CompanionDefaultMotions.SitMotionIndex, AnimatorControllerParameterType.Int);
                        AddSelector(hub, CompanionDefaultMotions.SitMotionIndex, Ones(motions.Count), stayWeight: 1f, avoidRepeat: false);
                    }

                    for (int m = 0; m < motions.Count; m++)
                    {
                        float my = y + 60f + m * 40f;
                        var start = context.AddClipState(machine, $"{style.Name}/{motions[m]}_Start", motions[m] + "_Start", new Vector3(900f, my));
                        var loop = context.AddClipState(machine, $"{style.Name}/{motions[m]}_Loop", motions[m] + "_Loop", new Vector3(1200f, my));
                        var end = context.AddClipState(machine, $"{style.Name}/{motions[m]}_End", motions[m] + "_End", new Vector3(1500f, my));

                        context.AddTransition(hub, start, 0.9f).AddCondition(AnimatorConditionMode.Equals, m, CompanionDefaultMotions.SitMotionIndex);
                        //動きの始まりと終わりの間のループは、行動が変わっても 1 周再生してから終わりへ
                        bool loopBetween = loop.motion != null;
                        if (loopBetween) context.AddInterruptTransitions(start);
                        else context.AddLeaveTransitions(start, exit);
                        context.AddTransition(start, loop, 0.9f);

                        //ループのたびに続けるか選び直す（とどまるか、同じ動きならループを続ける）。行動が変わったら動きの終わりへ
                        AddSelector(loop, CompanionDefaultMotions.SitMotionIndex, Ones(motions.Count), stayWeight: 2f, avoidRepeat: false);
                        context.AddLeaveTransitions(loop, end, actionExitTime: loopBetween ? CompanionControllerBuilder.Context.LoopLeaveExitTime : (float?)null);
                        var next = context.AddTransition(loop, end, 0.95f);
                        next.AddCondition(AnimatorConditionMode.NotEqual, m, CompanionDefaultMotions.SitMotionIndex);
                        next.AddCondition(AnimatorConditionMode.NotEqual, WeightedRandomPicker.Stay, CompanionDefaultMotions.SitMotionIndex);
                        context.AddTransition(loop, loop, 1f, 0f);

                        //座りが終わるなら Hub を経由せずに立つ
                        foreach (var conditions in context.InterruptConditions)
                        {
                            CompanionControllerBuilder.Context.AddConditions(context.AddTransition(end, null, null, 0.1f), conditions);
                        }
                        foreach (var conditions in context.ActionChangedConditions)
                        {
                            CompanionControllerBuilder.Context.AddConditions(context.AddTransition(end, exit, 0.9f), conditions);
                        }
                        context.AddTransition(end, hub, 0.9f);
                    }

                    //とどまる・動きがない系統では Hub を繰り返す
                    context.AddTransition(hub, hub, 1f, 0f);
                }

                if (defaultState != null) machine.defaultState = defaultState;
            }

            static float[] Ones(int count)
            {
                var weights = new float[count];
                for (int i = 0; i < count; i++) weights[i] = 1f;
                return weights;
            }

            static void AddSelector(AnimatorState state, string parameter, float[] weights, float stayWeight, bool avoidRepeat)
            {
                var selector = state.AddStateMachineBehaviour<RandomMotionSelector>();
                selector.parameterName = parameter;
                selector.weights = weights;
                selector.stayWeight = stayWeight;
                selector.avoidRepeat = avoidRepeat;
            }
        }

        sealed class ControllerContent : CompanionStateContent
        {
            readonly AnimatorController _source;

            public ControllerContent(AnimatorController source)
            {
                _source = source;
            }

            internal override void Build(CompanionControllerBuilder.Context context, AnimatorStateMachine machine)
            {
                if (_source == null || _source.layers.Length == 0)
                {
                    context.Report(new CharacterPackageIssue(CharacterPackageErrorCodes.WarnEmptyController,
                        "The controller is not set or has no layer. The state has no motion.", isError: false));
                    var empty = machine.AddState(context.Slot.ToString(), new Vector3(300f, 0f));
                    machine.defaultState = empty;
                    context.AddLeaveTransitions(empty, null);
                    if (context.Slot == CompanionAnimatorState.Landing) context.AddTransition(empty, null, 0.75f);
                    return;
                }

                foreach (var parameter in _source.parameters)
                {
                    context.AddParameter(parameter.name, parameter.type);
                }

                var copy = AnimatorStateMachineCopier.CopyInto(_source.layers[0].stateMachine, machine, context.Controller, context.Report);
                bool hasEndState = copy.States.Exists(IsEndState);

                //間に挟まったループ（最初の状態でも終わりの状態でもない、ループするクリップの状態）と、そこへ自動で進む前の状態
                var loops = new HashSet<AnimatorState>(copy.States.FindAll(s => IsLoopBetween(s, machine)));
                var leadIns = new HashSet<AnimatorState>(copy.States.FindAll(s => !IsEndState(s) && !loops.Contains(s) && Array.Exists(s.transitions,
                    t => t.destinationState != null && loops.Contains(t.destinationState) && t.hasExitTime && t.conditions.Length == 0)));

                foreach (var state in copy.States)
                {
                    if (IsEndState(state))
                    {
                        int authored = state.transitions.Length;
                        context.AddEndStateTransitions(state);
                        MoveAddedTransitionsFirst(state, authored);
                    } else
                    {
                        var mode = loops.Contains(state) ? LeaveMode.AfterLoop : leadIns.Contains(state) ? LeaveMode.InterruptOnly : LeaveMode.Immediate;
                        AddLeaveTransitions(context, state, mode);
                        //着地は動きが終わったら抜ける。終わりの状態がなければ、最初の状態が終わったら抜ける
                        if (!hasEndState && context.Slot == CompanionAnimatorState.Landing && state == machine.defaultState)
                        {
                            int authored = state.transitions.Length;
                            context.AddTransition(state, null, 0.9f);
                            MoveAddedTransitionsFirst(state, authored);
                        }
                    }
                }

                //入れ子のサブステートマシンを抜けたら、この中身を抜ける（親の既定の状態に戻らないように）
                foreach (var nested in copy.NestedMachines)
                {
                    copy.ParentOf(nested).AddStateMachineExitTransition(nested);
                }

                foreach (var state in copy.States)
                {
                    RemoveEndStateMarkers(state);
                }
            }

            static bool IsEndState(AnimatorState state)
            {
                return state != null && Array.Exists(state.behaviours, b => b is CompanionEndState);
            }

            /// <summary>
            /// 間に挟まったループの状態か（ループするクリップで、中身の最初の状態でも終わりの状態でもない）
            /// </summary>
            static bool IsLoopBetween(AnimatorState state, AnimatorStateMachine machine)
            {
                return state != machine.defaultState && !IsEndState(state) && state.motion is AnimationClip clip && clip.isLooping;
            }

            /// <summary>行動が変わったときの抜け方</summary>
            enum LeaveMode
            {
                /// <summary>すぐ抜ける</summary>
                Immediate,
                /// <summary>ループの 1 周の終わり近くまで待って抜ける（間に挟まったループ）</summary>
                AfterLoop,
                /// <summary>抜けない（ループの前の動き。作者の線でループへ進む）。割り込みだけで抜ける</summary>
                InterruptOnly,
            }

            /// <summary>
            /// 抜ける遷移を足して、評価の順を「割り込み → 終わりの状態へ → Exit へ → 作者のほかの遷移」にする。
            /// 作者が終わりの状態へ引いた遷移には、行動が変わった条件を足し、終了時間を外す（行動が変わったらすぐ終わりの動きへ移る。
            /// 終了時間を待つ間に、後ろの Exit への遷移が先に通ってしまうため）。作者の条件はそのまま残す。
            /// どの終わりの状態の条件も合わなければ Exit へ抜ける。
            /// 間に挟まったループでは、行動が変わったときの遷移（終わりの状態へ・Exit へ）を、ループの 1 周の終わり近くまで待たせる。
            /// その前の動きでは、行動が変わっても抜けない（作者が引いた終わりの状態への線は外す）
            /// </summary>
            static void AddLeaveTransitions(CompanionControllerBuilder.Context context, AnimatorState state, LeaveMode mode)
            {
                var actionChanged = context.ActionChangedConditions;
                var toEnd = new List<AnimatorStateTransition>();
                var others = new List<AnimatorStateTransition>();
                foreach (var transition in state.transitions)
                {
                    //着地には行動が変わる条件がないので、終わりの状態への遷移も作者のほかの遷移と同じに扱う
                    if (actionChanged.Length > 0 && IsEndState(transition.destinationState)) toEnd.Add(transition);
                    else others.Add(transition);
                }

                if (mode == LeaveMode.InterruptOnly)
                {
                    foreach (var transition in toEnd) state.RemoveTransition(transition);
                    toEnd.Clear();
                }

                float? actionExitTime = mode == LeaveMode.AfterLoop ? CompanionControllerBuilder.Context.LoopLeaveExitTime : (float?)null;
                var leaveToEnd = new List<AnimatorStateTransition>();
                foreach (var transition in toEnd)
                {
                    //条件を足す前に複製する（どれか 1 つの条件で抜けるため、条件の組ごとに遷移を分ける）
                    var leaves = new List<AnimatorStateTransition> { transition };
                    for (int i = 1; i < actionChanged.Length; i++) leaves.Add(CloneTransition(state, transition));
                    for (int i = 0; i < actionChanged.Length; i++)
                    {
                        var leave = leaves[i];
                        leave.hasExitTime = actionExitTime.HasValue;
                        leave.exitTime = actionExitTime ?? 0f;
                        CompanionControllerBuilder.Context.AddConditions(leave, actionChanged[i]);
                        leaveToEnd.Add(leave);
                    }
                }

                int before = state.transitions.Length;
                if (mode == LeaveMode.InterruptOnly) context.AddInterruptTransitions(state);
                else context.AddLeaveTransitions(state, null, actionExitTime: actionExitTime);
                var added = state.transitions;
                int interruptCount = context.InterruptConditions.Length;

                var ordered = new List<AnimatorStateTransition>();
                for (int i = before; i < before + interruptCount; i++) ordered.Add(added[i]);
                ordered.AddRange(leaveToEnd);
                for (int i = before + interruptCount; i < added.Length; i++) ordered.Add(added[i]);
                ordered.AddRange(others);
                state.transitions = ordered.ToArray();
            }

            static AnimatorStateTransition CloneTransition(AnimatorState from, AnimatorStateTransition source)
            {
                var clone = from.AddTransition(source.destinationState);
                clone.hasExitTime = source.hasExitTime;
                clone.exitTime = source.exitTime;
                clone.hasFixedDuration = source.hasFixedDuration;
                clone.duration = source.duration;
                clone.offset = source.offset;
                clone.interruptionSource = source.interruptionSource;
                clone.orderedInterruption = source.orderedInterruption;
                clone.canTransitionToSelf = source.canTransitionToSelf;
                clone.mute = source.mute;
                clone.solo = source.solo;
                foreach (var c in source.conditions) clone.AddCondition(c.mode, c.threshold, c.parameter);
                return clone;
            }

            static void MoveAddedTransitionsFirst(AnimatorState state, int authoredCount)
            {
                var transitions = state.transitions;
                if (authoredCount == 0 || authoredCount == transitions.Length) return;

                var reordered = new AnimatorStateTransition[transitions.Length];
                Array.Copy(transitions, authoredCount, reordered, 0, transitions.Length - authoredCount);
                Array.Copy(transitions, 0, reordered, transitions.Length - authoredCount, authoredCount);
                state.transitions = reordered;
            }
        }
    }
}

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
        /// endStateName を指定すると、行動が変わったときはその状態を再生してから抜ける
        /// </summary>
        public static CompanionStateContent FromController(AnimatorController source, string endStateName = null)
        {
            return new ControllerContent(source, endStateName);
        }

        /// <summary>machine（空のサブステートマシン）に中身を作り、既定の状態を設定する</summary>
        internal abstract void Build(CompanionControllerBuilder.Context context, AnimatorStateMachine machine);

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

                    if (enter != null)
                    {
                        context.AddLeaveTransitions(enter, exit);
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

                    context.AddLeaveTransitions(hub, exit);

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
                        context.AddLeaveTransitions(start, exit);
                        context.AddTransition(start, loop, 0.9f);

                        //ループのたびに続けるか選び直す（とどまるか、同じ動きならループを続ける）。行動が変わったら動きの終わりへ
                        AddSelector(loop, CompanionDefaultMotions.SitMotionIndex, Ones(motions.Count), stayWeight: 2f, avoidRepeat: false);
                        context.AddLeaveTransitions(loop, end);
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
            readonly string _endStateName;

            public ControllerContent(AnimatorController source, string endStateName)
            {
                _source = source;
                _endStateName = string.IsNullOrEmpty(endStateName) ? null : endStateName;
            }

            internal override void Build(CompanionControllerBuilder.Context context, AnimatorStateMachine machine)
            {
                if (_source == null || _source.layers.Length == 0)
                {
                    context.Warn("The controller is not set or has no layer. The state has no motion.");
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

                var copy = AnimatorStateMachineCopier.CopyInto(_source.layers[0].stateMachine, machine, context.Controller, context.Warn);

                AnimatorState endState = null;
                if (_endStateName != null)
                {
                    endState = copy.FindState(_endStateName);
                    if (endState == null) context.Warn($"The end state '{_endStateName}' was not found. The content leaves without it.");
                }

                //SDK が足す遷移は、作者の遷移より先に評価させる（作者の終了時間の遷移と重なっても、抜けるのを遅らせない）
                foreach (var state in copy.States)
                {
                    int authored = state.transitions.Length;
                    if (state == endState)
                    {
                        context.AddEndStateTransitions(endState);
                    } else
                    {
                        context.AddLeaveTransitions(state, endState);
                        //着地は動きが終わったら抜ける。終わりの状態がなければ、最初の状態が終わったら抜ける
                        if (endState == null && context.Slot == CompanionAnimatorState.Landing && state == machine.defaultState)
                        {
                            context.AddTransition(state, null, 0.9f);
                        }
                    }
                    MoveAddedTransitionsFirst(state, authored);
                }

                //入れ子のサブステートマシンを抜けたら、この中身を抜ける（親の既定の状態に戻らないように）
                foreach (var nested in copy.NestedMachines)
                {
                    copy.ParentOf(nested).AddStateMachineExitTransition(nested);
                }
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

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Antem0613.MatieCoreSDK.Editor
{
    /// <summary>
    /// ステートマシンの中身を、別のコントローラーのステートマシンの中に複製する（Unity にはコントローラーをまたいで複製する API がないため）。
    /// 状態・遷移・StateMachineBehaviour・入れ子のサブステートマシン・ブレンドツリーを複製する。
    /// StateMachineBehaviour は MatieCoreSDK のものだけを複製する（ほかはアプリにないため動かない。SDK-ANIM-002）。
    /// 元のステートマシンの Any State の遷移は、複製先では全体に効いてしまうため、既定では複製しない（警告する）。
    /// 複製先がレイヤーのルートなら、Any State もそのレイヤーの中だけに効くので複製してよい（copyAnyState）
    /// </summary>
    public static class AnimatorStateMachineCopier
    {
        public sealed class Copy
        {
            readonly Dictionary<AnimatorStateMachine, AnimatorStateMachine> _parents = new Dictionary<AnimatorStateMachine, AnimatorStateMachine>();

            /// <summary>複製したすべての状態（入れ子の中も含む）</summary>
            public readonly List<AnimatorState> States = new List<AnimatorState>();

            /// <summary>複製した入れ子のサブステートマシン</summary>
            public readonly List<AnimatorStateMachine> NestedMachines = new List<AnimatorStateMachine>();

            public AnimatorStateMachine ParentOf(AnimatorStateMachine nested) => _parents[nested];

            internal void AddNested(AnimatorStateMachine nested, AnimatorStateMachine parent)
            {
                NestedMachines.Add(nested);
                _parents[nested] = parent;
            }

            /// <summary>名前で状態を探す（同じ名前が複数あれば最初のもの）</summary>
            public AnimatorState FindState(string name)
            {
                foreach (var state in States)
                {
                    if (state.name == name) return state;
                }

                return null;
            }
        }

        /// <summary>
        /// source の中身を destination（空のステートマシン）に複製する。destination の既定の状態も設定する
        /// </summary>
        public static Copy CopyInto(AnimatorStateMachine source, AnimatorStateMachine destination, AnimatorController controller, Action<CharacterPackageIssue> report = null,
            bool copyAnyState = false)
        {
            report ??= _ => { };
            var copy = new Copy();
            var states = new Dictionary<AnimatorState, AnimatorState>();
            var machines = new Dictionary<AnimatorStateMachine, AnimatorStateMachine> { [source] = destination };
            var blendTrees = new Dictionary<BlendTree, BlendTree>();

            CopyStructure(source, destination, controller, copy, states, machines, blendTrees, report);

            if (copyAnyState)
            {
                foreach (var transition in source.anyStateTransitions)
                {
                    AnimatorStateTransition created = null;
                    if (transition.destinationState != null && states.TryGetValue(transition.destinationState, out var toState))
                    {
                        created = destination.AddAnyStateTransition(toState);
                    } else if (transition.destinationStateMachine != null && machines.TryGetValue(transition.destinationStateMachine, out var toMachine))
                    {
                        created = destination.AddAnyStateTransition(toMachine);
                    }

                    if (created == null)
                    {
                        report(Dropped($"An Any State transition in '{source.name}' points outside the copied content and was not copied."));
                        continue;
                    }
                    CopyTransitionSettings(transition, created);
                }
            } else if (source.anyStateTransitions.Length > 0)
            {
                report(new CharacterPackageIssue(CharacterPackageErrorCodes.WarnAnyStateRemoved,
                    $"{source.anyStateTransitions.Length} Any State transition(s) in '{source.name}' were not copied. Use transitions between states instead.", isError: false));
            }

            foreach (var pair in machines)
            {
                CopyMachineTransitions(pair.Key, pair.Value, states, machines, report);
            }

            foreach (var pair in states)
            {
                foreach (var transition in pair.Key.transitions)
                {
                    var created = CreateStateTransition(pair.Value, transition, states, machines, report);
                    if (created != null) CopyTransitionSettings(transition, created);
                }
            }

            return copy;
        }

        static void CopyStructure(AnimatorStateMachine source, AnimatorStateMachine destination, AnimatorController controller, Copy copy,
            Dictionary<AnimatorState, AnimatorState> states, Dictionary<AnimatorStateMachine, AnimatorStateMachine> machines,
            Dictionary<BlendTree, BlendTree> blendTrees, Action<CharacterPackageIssue> report)
        {
            destination.entryPosition = source.entryPosition;
            destination.exitPosition = source.exitPosition;
            destination.anyStatePosition = source.anyStatePosition;
            destination.parentStateMachinePosition = source.parentStateMachinePosition;
            CopyBehaviours(source.behaviours, type => destination.AddStateMachineBehaviour(type), source.name, report);

            foreach (var child in source.states)
            {
                var src = child.state;
                var dst = destination.AddState(src.name, child.position);
                dst.motion = CopyMotion(src.motion, controller, blendTrees);
                dst.speed = src.speed;
                dst.speedParameter = src.speedParameter;
                dst.speedParameterActive = src.speedParameterActive;
                dst.cycleOffset = src.cycleOffset;
                dst.cycleOffsetParameter = src.cycleOffsetParameter;
                dst.cycleOffsetParameterActive = src.cycleOffsetParameterActive;
                dst.mirror = src.mirror;
                dst.mirrorParameter = src.mirrorParameter;
                dst.mirrorParameterActive = src.mirrorParameterActive;
                dst.timeParameter = src.timeParameter;
                dst.timeParameterActive = src.timeParameterActive;
                dst.iKOnFeet = src.iKOnFeet;
                dst.writeDefaultValues = src.writeDefaultValues;
                dst.tag = src.tag;
                CopyBehaviours(src.behaviours, type => dst.AddStateMachineBehaviour(type), src.name, report);
                states[src] = dst;
                copy.States.Add(dst);
            }

            foreach (var child in source.stateMachines)
            {
                var nested = destination.AddStateMachine(child.stateMachine.name, child.position);
                machines[child.stateMachine] = nested;
                copy.AddNested(nested, destination);
                CopyStructure(child.stateMachine, nested, controller, copy, states, machines, blendTrees, report);
            }

            if (source.defaultState != null && states.TryGetValue(source.defaultState, out var defaultState))
            {
                destination.defaultState = defaultState;
            }
        }

        static void CopyBehaviours(StateMachineBehaviour[] behaviours, Func<Type, StateMachineBehaviour> add, string ownerName,
            Action<CharacterPackageIssue> report)
        {
            foreach (var behaviour in behaviours)
            {
                if (behaviour == null) continue;
                var type = behaviour.GetType();
                if (type.Assembly != typeof(CompanionStateSignal).Assembly)
                {
                    report(new CharacterPackageIssue(CharacterPackageErrorCodes.AnimUnsupportedBehaviour,
                        $"'{ownerName}' has '{type.Name}', which is not provided by MatieCoreSDK and does not run in the app."));
                    continue;
                }

                var created = add(type);
                EditorUtility.CopySerialized(behaviour, created);
            }
        }

        /// <summary>
        /// クリップはそのまま参照する。ブレンドツリーは元のコントローラーの中にあるので、複製先のコントローラーの中に作り直す
        /// </summary>
        static Motion CopyMotion(Motion motion, AnimatorController controller, Dictionary<BlendTree, BlendTree> blendTrees)
        {
            if (!(motion is BlendTree tree)) return motion;
            if (blendTrees.TryGetValue(tree, out var existing)) return existing;

            var copied = UnityEngine.Object.Instantiate(tree);
            copied.name = tree.name;
            copied.hideFlags = HideFlags.HideInHierarchy;
            blendTrees[tree] = copied;
            if (AssetDatabase.Contains(controller)) AssetDatabase.AddObjectToAsset(copied, controller);

            var children = copied.children;
            for (int i = 0; i < children.Length; i++)
            {
                children[i].motion = CopyMotion(children[i].motion, controller, blendTrees);
            }
            copied.children = children;
            return copied;
        }

        static void CopyMachineTransitions(AnimatorStateMachine source, AnimatorStateMachine destination,
            Dictionary<AnimatorState, AnimatorState> states, Dictionary<AnimatorStateMachine, AnimatorStateMachine> machines, Action<CharacterPackageIssue> report)
        {
            foreach (var entry in source.entryTransitions)
            {
                AnimatorTransition created = null;
                if (entry.destinationState != null && states.TryGetValue(entry.destinationState, out var toState))
                {
                    created = destination.AddEntryTransition(toState);
                } else if (entry.destinationStateMachine != null && machines.TryGetValue(entry.destinationStateMachine, out var toMachine))
                {
                    created = destination.AddEntryTransition(toMachine);
                }

                if (created == null)
                {
                    report(Dropped($"An entry transition in '{source.name}' points outside the copied content and was not copied."));
                    continue;
                }
                CopyConditions(entry, created);
            }

            foreach (var child in source.stateMachines)
            {
                var nested = machines[child.stateMachine];
                foreach (var transition in source.GetStateMachineTransitions(child.stateMachine))
                {
                    AnimatorTransition created = null;
                    if (transition.isExit)
                    {
                        created = destination.AddStateMachineExitTransition(nested);
                    } else if (transition.destinationState != null && states.TryGetValue(transition.destinationState, out var toState))
                    {
                        created = destination.AddStateMachineTransition(nested, toState);
                    } else if (transition.destinationStateMachine != null && machines.TryGetValue(transition.destinationStateMachine, out var toMachine))
                    {
                        created = destination.AddStateMachineTransition(nested, toMachine);
                    }

                    if (created == null)
                    {
                        report(Dropped($"A transition from '{child.stateMachine.name}' points outside the copied content and was not copied."));
                        continue;
                    }
                    CopyConditions(transition, created);
                }
            }
        }

        static AnimatorStateTransition CreateStateTransition(AnimatorState from, AnimatorStateTransition transition,
            Dictionary<AnimatorState, AnimatorState> states, Dictionary<AnimatorStateMachine, AnimatorStateMachine> machines, Action<CharacterPackageIssue> report)
        {
            if (transition.isExit) return from.AddExitTransition();
            if (transition.destinationState != null && states.TryGetValue(transition.destinationState, out var toState)) return from.AddTransition(toState);
            if (transition.destinationStateMachine != null && machines.TryGetValue(transition.destinationStateMachine, out var toMachine)) return from.AddTransition(toMachine);

            report(Dropped($"A transition from '{from.name}' points outside the copied content and was not copied."));
            return null;
        }

        static CharacterPackageIssue Dropped(string detail) =>
            new CharacterPackageIssue(CharacterPackageErrorCodes.WarnTransitionDropped, detail, isError: false);

        static void CopyTransitionSettings(AnimatorStateTransition source, AnimatorStateTransition destination)
        {
            destination.hasExitTime = source.hasExitTime;
            destination.exitTime = source.exitTime;
            destination.hasFixedDuration = source.hasFixedDuration;
            destination.duration = source.duration;
            destination.offset = source.offset;
            destination.interruptionSource = source.interruptionSource;
            destination.orderedInterruption = source.orderedInterruption;
            destination.canTransitionToSelf = source.canTransitionToSelf;
            destination.mute = source.mute;
            destination.solo = source.solo;
            destination.name = source.name;
            CopyConditions(source, destination);
        }

        static void CopyConditions(AnimatorTransitionBase source, AnimatorTransitionBase destination)
        {
            foreach (var condition in source.conditions)
            {
                destination.AddCondition(condition.mode, condition.threshold, condition.parameter);
            }
        }
    }
}

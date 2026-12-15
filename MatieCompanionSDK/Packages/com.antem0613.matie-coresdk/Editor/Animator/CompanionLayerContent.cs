using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Antem0613.MatieCoreSDK.Editor
{
    /// <summary>
    /// 状態の動きの上に重ねるレイヤーの枠（spec/sdk.md §2.5）。重ねる順は <see cref="CompanionLayerContent.Order"/>
    /// </summary>
    public enum CompanionLayerSlot
    {
        /// <summary>手を振るなどの身振り。アバターマスクで動かす部位を絞る</summary>
        Gesture,
        /// <summary>表情。ブレンドシェイプだけを動かす</summary>
        Expression,
    }

    /// <summary>
    /// レイヤーの枠に入れる中身。作者のコントローラーのベースレイヤーを、枠の名前のレイヤーとして足す。
    /// ブレンドは上書き（Override）、重みは 1。アバターマスクは、作者がベースレイヤーの設定に付けたものを使う（なければ全身）。レイヤーはアプリの行動とは関係しないので、抜ける遷移・合図は足さない。
    /// Any State の遷移はそのレイヤーの中だけに効くので、そのまま使える
    /// </summary>
    public sealed class CompanionLayerContent
    {
        /// <summary>重ねる順（ベースの次から）</summary>
        public static readonly CompanionLayerSlot[] Order = { CompanionLayerSlot.Gesture, CompanionLayerSlot.Expression };

        readonly AnimatorController _source;

        CompanionLayerContent(AnimatorController source)
        {
            _source = source;
        }

        /// <summary>
        /// 作者のコントローラーのベースレイヤーを使う
        /// </summary>
        public static CompanionLayerContent FromController(AnimatorController source)
        {
            return new CompanionLayerContent(source);
        }

        internal void Build(AnimatorController controller, CompanionLayerSlot slot, Action<CharacterPackageIssue> report)
        {
            if (_source == null || _source.layers.Length == 0)
            {
                report(new CharacterPackageIssue(CharacterPackageErrorCodes.WarnEmptyController,
                    "The controller is not set or has no layer. The layer was not added.", isError: false));
                return;
            }

            foreach (var parameter in _source.parameters)
            {
                CompanionControllerBuilder.AddParameter(controller, parameter.name, parameter.type, report);
            }

            //AddLayer(string) はステートマシンをアセットに保存しないため、自分で作って足す
            var machine = new AnimatorStateMachine { name = slot.ToString(), hideFlags = HideFlags.HideInHierarchy };
            if (AssetDatabase.Contains(controller)) AssetDatabase.AddObjectToAsset(machine, controller);
            controller.AddLayer(new AnimatorControllerLayer
            {
                name = slot.ToString(),
                stateMachine = machine,
                blendingMode = AnimatorLayerBlendingMode.Override,
                defaultWeight = 1f,
                avatarMask = _source.layers[0].avatarMask,
            });

            var copy = AnimatorStateMachineCopier.CopyInto(_source.layers[0].stateMachine, machine, controller, report, copyAnyState: true);
            foreach (var state in copy.States)
            {
                CompanionStateContent.RemoveEndStateMarkers(state);
            }

            WarnDeadEnds(machine, copy, report);
            if (slot == CompanionLayerSlot.Expression)
            {
                WarnNonBlendShapeClips(copy, report);
            }
        }

        /// <summary>
        /// 入ったら抜けられない状態（出る遷移がなく、Any State からもほかの状態へ移れない）を警告する。
        /// レイヤーはそこで止まり、重み 1 で上書きし続けるため、下の行動の動きが見えなくなる。既定の状態（何もしない状態）は除く
        /// </summary>
        static void WarnDeadEnds(AnimatorStateMachine machine, AnimatorStateMachineCopier.Copy copy, Action<CharacterPackageIssue> report)
        {
            foreach (var state in copy.States)
            {
                if (state == machine.defaultState || state.transitions.Length > 0) continue;
                if (Array.Exists(machine.anyStateTransitions, t => t.destinationState != state)) continue;

                report(new CharacterPackageIssue(CharacterPackageErrorCodes.WarnLayerDeadEnd,
                    $"The state '{state.name}' has no transition out. Once entered, the layer stays there and keeps overriding the motion below.",
                    isError: false));
            }
        }

        /// <summary>
        /// 表情のレイヤーで、ブレンドシェイプ以外（骨など）を動かすクリップを警告する（行動の動きを上書きしてしまうため）
        /// </summary>
        static void WarnNonBlendShapeClips(AnimatorStateMachineCopier.Copy copy, Action<CharacterPackageIssue> report)
        {
            var clips = new HashSet<AnimationClip>();
            foreach (var state in copy.States)
            {
                CollectClips(state.motion, clips);
            }

            foreach (var clip in clips)
            {
                if (clip.humanMotion || !OnlyBlendShapes(clip))
                {
                    report(new CharacterPackageIssue(CharacterPackageErrorCodes.WarnExpressionMovesBones,
                        $"The clip '{clip.name}' moves more than blend shapes. The expression layer should move only blend shapes.", isError: false));
                }
            }
        }

        static bool OnlyBlendShapes(AnimationClip clip)
        {
            foreach (var binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (binding.type != typeof(SkinnedMeshRenderer) || !binding.propertyName.StartsWith("blendShape.", StringComparison.Ordinal)) return false;
            }

            return AnimationUtility.GetObjectReferenceCurveBindings(clip).Length == 0;
        }

        static void CollectClips(Motion motion, HashSet<AnimationClip> clips)
        {
            if (motion is AnimationClip clip)
            {
                clips.Add(clip);
            } else if (motion is BlendTree tree)
            {
                foreach (var child in tree.children) CollectClips(child.motion, clips);
            }
        }
    }
}

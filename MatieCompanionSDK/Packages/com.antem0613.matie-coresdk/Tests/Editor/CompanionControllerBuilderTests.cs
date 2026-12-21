using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Antem0613.MatieCoreSDK.Tests;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Antem0613.MatieCoreSDK.Editor.Tests
{
    /// <summary>
    /// コントローラーの組み立て（CompanionControllerBuilder）と、作者のコントローラーの差し込みのテスト
    /// </summary>
    class CompanionControllerBuilderTests
    {
        const string Folder = "Assets/MatieCoreSDKTestTemp";
        const string OutputPath = Folder + "/Built.controller";

        readonly Dictionary<string, AnimationClip> _clips = new Dictionary<string, AnimationClip>();

        [SetUp]
        public void SetUp()
        {
            AssetDatabase.DeleteAsset(Folder);
            AssetDatabase.CreateFolder("Assets", "MatieCoreSDKTestTemp");
            _clips.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(Folder);
        }

        AnimationClip Clip(string name)
        {
            if (_clips.TryGetValue(name, out var clip)) return clip;

            clip = new AnimationClip { name = name };
            AssetDatabase.CreateAsset(clip, $"{Folder}/{name}.anim");
            _clips[name] = clip;
            return clip;
        }

        static AnimatorStateMachine Machine(AnimatorController controller, CompanionAnimatorState slot)
        {
            return controller.layers[0].stateMachine.stateMachines.Single(m => m.stateMachine.name == slot.ToString()).stateMachine;
        }

        static IEnumerable<AnimatorState> AllStates(AnimatorStateMachine machine)
        {
            foreach (var child in machine.states) yield return child.state;
            foreach (var child in machine.stateMachines)
            {
                foreach (var state in AllStates(child.stateMachine)) yield return state;
            }
        }

        static bool HasIssue(CompanionControllerBuilder.Result result, string code, bool isError, string detailPart = null)
        {
            return result.Issues.Any(i => i.code == code && i.isError == isError && (detailPart == null || i.detail.Contains(detailPart)));
        }

        static bool HasCondition(AnimatorTransitionBase transition, string parameter, AnimatorConditionMode mode)
        {
            return transition.conditions.Any(c => c.parameter == parameter && c.mode == mode);
        }

        [Test]
        public void Build_WithoutClips_CreatesEveryStateWithSignalAndRouting()
        {
            var result = CompanionControllerBuilder.Build(OutputPath, new CompanionControllerBuilder.Settings());
            var controller = result.Controller;

            foreach (var name in CompanionAnimatorParameters.ReservedNames)
            {
                Assert.IsTrue(controller.parameters.Any(p => p.name == name), name);
            }

            foreach (CompanionAnimatorState slot in System.Enum.GetValues(typeof(CompanionAnimatorState)))
            {
                var machine = Machine(controller, slot);
                var signal = machine.behaviours.OfType<CompanionStateSignal>().Single();
                Assert.AreEqual(slot, signal.state);
                Assert.IsNotNull(machine.defaultState, slot.ToString());
                //抜けた後の行き先が明示されている（最後は条件なしの予備）
                var routes = controller.layers[0].stateMachine.GetStateMachineTransitions(machine);
                Assert.IsTrue(routes.Length > 0, slot.ToString());
                Assert.AreEqual(0, routes.Last().conditions.Length, slot.ToString());
            }

            Assert.IsTrue(AllStates(Machine(controller, CompanionAnimatorState.Walk)).All(s => s.tag == CompanionAnimatorParameters.WalkStateTag));
            Assert.Contains(CompanionDefaultMotions.Walk, result.MissingClips);
            //掴まれ・落下を使う Any State の遷移は作らない
            Assert.AreEqual(0, controller.layers[0].stateMachine.anyStateTransitions.Length);
        }

        [Test]
        public void Build_AirborneRoutesGoToLandingBeforeGround()
        {
            var controller = CompanionControllerBuilder.Build(OutputPath, new CompanionControllerBuilder.Settings()).Controller;
            var root = controller.layers[0].stateMachine;
            var grabbed = Machine(controller, CompanionAnimatorState.Grabbed);

            var destinations = root.GetStateMachineTransitions(grabbed).Select(t => t.destinationStateMachine.name).ToList();
            Assert.Contains(CompanionAnimatorState.Falling.ToString(), destinations);
            Assert.AreEqual(CompanionAnimatorState.Landing.ToString(), destinations.Last());
            CollectionAssert.DoesNotContain(destinations, CompanionAnimatorState.Idle.ToString());
        }

        [Test]
        public void DefaultMotions_AllClipsAreBundled()
        {
            var names = new List<string>
            {
                CompanionDefaultMotions.IdleHub, CompanionDefaultMotions.Walk, CompanionDefaultMotions.Grabbed,
                CompanionDefaultMotions.Falling, CompanionDefaultMotions.Landing,
            };
            names.AddRange(CompanionDefaultMotions.Idles);
            foreach (var style in CompanionDefaultMotions.SitStyles)
            {
                names.AddRange(new[] { style.EnterClip, style.HubClip, style.ExitClip });
                foreach (var motion in style.Motions) names.AddRange(new[] { motion + "_Start", motion + "_Loop", motion + "_End" });
            }

            foreach (var name in names)
            {
                Assert.IsNotNull(CompanionDefaultMotions.FindClip(name), $"{CompanionDefaultMotions.ClipFolder}/{name}.anim がない");
            }
        }

        [Test]
        public void Build_DefaultSit_UsesStyleSelectedBeforeEntering()
        {
            var settings = new CompanionControllerBuilder.Settings { FindClip = Clip };
            var controller = CompanionControllerBuilder.Build(OutputPath, settings).Controller;

            var sit = Machine(controller, CompanionAnimatorState.Sit);
            Assert.AreEqual(CompanionDefaultMotions.SitStyles.Length, sit.entryTransitions.Length);
            Assert.IsTrue(sit.entryTransitions.All(t => t.conditions.Single().parameter == CompanionDefaultMotions.SitStyleIndex));

            bool SelectsStyle(AnimatorStateMachine machine) =>
                machine.behaviours.OfType<RandomMotionSelector>().Any(s => s.parameterName == CompanionDefaultMotions.SitStyleIndex);
            Assert.IsTrue(SelectsStyle(Machine(controller, CompanionAnimatorState.Idle)));
            Assert.IsTrue(SelectsStyle(Machine(controller, CompanionAnimatorState.Landing)));
            Assert.IsFalse(SelectsStyle(sit));

            var idleHub = Machine(controller, CompanionAnimatorState.Idle).defaultState;
            Assert.AreEqual(CompanionDefaultMotions.IdleHub, idleHub.motion.name);
            //待機の動きを選ぶパラメーターは、Hub のほかに動きがあるときだけ作る
            Assert.AreEqual(CompanionDefaultMotions.Idles.Length > 0, controller.parameters.Any(p => p.name == CompanionDefaultMotions.IdleIndex));
        }

        [Test]
        public void Build_DefaultSit_PlaysTheLoopOnceBeforeStandingUp()
        {
            var settings = new CompanionControllerBuilder.Settings { FindClip = Clip };
            var sit = Machine(CompanionControllerBuilder.Build(OutputPath, settings).Controller, CompanionAnimatorState.Sit);
            var style = CompanionDefaultMotions.SitStyles[0];
            AnimatorState State(string name) => sit.states.Single(s => s.state.name == style.Name + "/" + name).state;
            var enter = State("Enter");
            var hub = State("Hub");
            var exit = State("Exit");

            //座り始めは、行動が変わっても立たずに Hub へ進む（割り込みではすぐ抜ける）
            Assert.IsFalse(enter.transitions.Any(t => HasCondition(t, CompanionAnimatorParameters.GroundAction, AnimatorConditionMode.NotEqual)));
            Assert.IsTrue(enter.transitions.Any(t => t.isExit && !t.hasExitTime && HasCondition(t, CompanionAnimatorParameters.IsGrabbed, AnimatorConditionMode.If)));
            Assert.IsTrue(enter.transitions.Any(t => t.destinationState == hub));

            //Hub は、行動が変わったら 1 周の終わり近くで立つ。その遷移は Hub のほかの遷移より先に調べる
            var leave = hub.transitions.Single(t => t.destinationState == exit);
            Assert.IsTrue(HasCondition(leave, CompanionAnimatorParameters.GroundAction, AnimatorConditionMode.NotEqual));
            Assert.IsTrue(leave.hasExitTime);
            Assert.AreEqual(CompanionControllerBuilder.Context.LoopLeaveExitTime, leave.exitTime, 1e-4f);
            Assert.Less(leave.exitTime, 1f, "1 未満でないと周ごとに調べられない");
            var others = hub.transitions.Where(t => !t.isExit && t.destinationState != exit).ToList();
            Assert.IsTrue(others.All(t => System.Array.IndexOf(hub.transitions, t) > System.Array.IndexOf(hub.transitions, leave)));
            Assert.IsTrue(hub.transitions.Any(t => t.isExit && !t.hasExitTime && HasCondition(t, CompanionAnimatorParameters.IsFalling, AnimatorConditionMode.If)));
        }

        AnimationClip LoopingClip(string name)
        {
            var clip = Clip(name);
            var clipSettings = AnimationUtility.GetAnimationClipSettings(clip);
            clipSettings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, clipSettings);
            return clip;
        }

        [Test]
        public void FromController_LoopBetweenStartAndEnd_PlaysOnceBeforeTheEnd()
        {
            var source = AnimatorController.CreateAnimatorControllerAtPath(Folder + "/LoopSource.controller");
            var root = source.layers[0].stateMachine;
            var start = root.AddState("Start");
            start.motion = Clip("StartClip");
            var loop = root.AddState("Loop");
            loop.motion = LoopingClip("LoopClip");
            var end = root.AddState("End");
            end.AddStateMachineBehaviour<CompanionEndState>();
            root.defaultState = start;
            start.AddTransition(loop).hasExitTime = true;
            start.AddTransition(end).hasExitTime = true;
            loop.AddTransition(end).hasExitTime = true;

            var settings = new CompanionControllerBuilder.Settings();
            settings.Contents[CompanionAnimatorState.Sit] = CompanionStateContent.FromController(source);
            var sit = Machine(CompanionControllerBuilder.Build(OutputPath, settings).Controller, CompanionAnimatorState.Sit);
            AnimatorState State(string name) => sit.states.Single(s => s.state.name == name).state;

            //ループの前の動きは、行動が変わっても抜けず、作者の線でループへ進む（終わりへの線は外す）
            var startCopy = State("Start");
            Assert.IsFalse(startCopy.transitions.Any(t => HasCondition(t, CompanionAnimatorParameters.GroundAction, AnimatorConditionMode.NotEqual)));
            Assert.IsFalse(startCopy.transitions.Any(t => t.destinationState == State("End")));
            Assert.IsTrue(startCopy.transitions.Any(t => t.destinationState == State("Loop")));
            Assert.IsTrue(startCopy.transitions.Any(t => t.isExit && HasCondition(t, CompanionAnimatorParameters.IsGrabbed, AnimatorConditionMode.If)));

            //ループは、行動が変わったら 1 周の終わり近くで終わりの状態へ（どれも合わなければ Exit へ）
            var loopCopy = State("Loop");
            var toEnd = loopCopy.transitions.Single(t => t.destinationState == State("End"));
            Assert.IsTrue(HasCondition(toEnd, CompanionAnimatorParameters.GroundAction, AnimatorConditionMode.NotEqual));
            Assert.IsTrue(toEnd.hasExitTime);
            Assert.AreEqual(CompanionControllerBuilder.Context.LoopLeaveExitTime, toEnd.exitTime, 1e-4f);
            var toExit = loopCopy.transitions.Single(t => t.isExit && HasCondition(t, CompanionAnimatorParameters.GroundAction, AnimatorConditionMode.NotEqual));
            Assert.IsTrue(toExit.hasExitTime);
            Assert.Less(System.Array.IndexOf(loopCopy.transitions, toEnd), System.Array.IndexOf(loopCopy.transitions, toExit));
            //割り込みはすぐ抜ける
            Assert.IsTrue(loopCopy.transitions.Any(t => t.isExit && !t.hasExitTime && HasCondition(t, CompanionAnimatorParameters.IsGrabbed, AnimatorConditionMode.If)));
        }

        /// <summary>
        /// A・B のどちらかを再生し、それぞれに終わりの状態（EndA・EndB）がある中身。withEndStates が false なら終わりの状態の印を付けない
        /// </summary>
        AnimatorController CreateSourceController(bool withEndStates = true)
        {
            var source = AnimatorController.CreateAnimatorControllerAtPath(Folder + "/Source.controller");
            source.AddParameter("MyParam", AnimatorControllerParameterType.Float);
            source.AddParameter("MyIndex", AnimatorControllerParameterType.Int);
            source.AddParameter(CompanionAnimatorParameters.GroundAction, AnimatorControllerParameterType.Bool);
            source.AddParameter(CompanionAnimatorParameters.IsSpeaking, AnimatorControllerParameterType.Bool);
            var root = source.layers[0].stateMachine;
            var a = root.AddState("A");
            a.motion = Clip("ClipA");
            a.AddStateMachineBehaviour<SetCharacterYOffset>().yOffset = -0.3f;
            var b = root.AddState("B");
            var endA = root.AddState("EndA");
            var endB = root.AddState("EndB");
            if (withEndStates)
            {
                endA.AddStateMachineBehaviour<CompanionEndState>();
                endB.AddStateMachineBehaviour<CompanionEndState>();
            }
            root.defaultState = a;
            var ab = a.AddTransition(b);
            ab.hasExitTime = true;
            ab.exitTime = 0.8f;
            //作者が引いた終わりへの線（エディターで引いた線と同じく終了時間あり）
            a.AddTransition(endA).hasExitTime = true;
            b.AddTransition(endB).AddCondition(AnimatorConditionMode.Equals, 1, "MyIndex");
            root.AddAnyStateTransition(b);
            var nested = root.AddStateMachine("Nested");
            nested.AddState("C");
            return source;
        }

        [Test]
        public void FromController_CopiesContentAndLeavesThroughEachEndState()
        {
            var source = CreateSourceController();
            var settings = new CompanionControllerBuilder.Settings();
            settings.Contents[CompanionAnimatorState.Sit] = CompanionStateContent.FromController(source);
            var result = CompanionControllerBuilder.Build(OutputPath, settings);
            var sit = Machine(result.Controller, CompanionAnimatorState.Sit);

            AnimatorState State(string name) => sit.states.Single(s => s.state.name == name).state;
            var a = State("A");
            var b = State("B");
            Assert.AreEqual(a, sit.defaultState);
            Assert.AreEqual(-0.3f, a.behaviours.OfType<SetCharacterYOffset>().Single().yOffset);

            //割り込み（掴まれ・落下）はすぐ Exit へ → 行動が変わったら作者が引いた終わりの状態へ → どれも合わなければ Exit へ → 作者のほかの遷移
            var transitions = a.transitions;
            Assert.AreEqual(5, transitions.Length);
            Assert.IsTrue(transitions[0].isExit && HasCondition(transitions[0], CompanionAnimatorParameters.IsGrabbed, AnimatorConditionMode.If));
            Assert.IsTrue(transitions[1].isExit && HasCondition(transitions[1], CompanionAnimatorParameters.IsFalling, AnimatorConditionMode.If));
            Assert.AreEqual(State("EndA"), transitions[2].destinationState);
            Assert.IsTrue(HasCondition(transitions[2], CompanionAnimatorParameters.GroundAction, AnimatorConditionMode.NotEqual));
            Assert.IsFalse(transitions[2].hasExitTime);
            Assert.IsTrue(transitions[3].isExit && HasCondition(transitions[3], CompanionAnimatorParameters.GroundAction, AnimatorConditionMode.NotEqual));
            Assert.AreEqual(b, transitions[4].destinationState);
            Assert.AreEqual(0.8f, transitions[4].exitTime, 1e-4f);

            //作者の条件は残る（再生した動きに合う終わりへ）
            var bToEnd = b.transitions.Single(t => t.destinationState == State("EndB"));
            Assert.IsTrue(HasCondition(bToEnd, "MyIndex", AnimatorConditionMode.Equals));
            Assert.IsTrue(HasCondition(bToEnd, CompanionAnimatorParameters.GroundAction, AnimatorConditionMode.NotEqual));

            //終わりの状態は、動きが終わったら抜ける
            foreach (var end in new[] { State("EndA"), State("EndB") })
            {
                Assert.IsTrue(end.transitions.Any(t => t.isExit && t.hasExitTime && t.conditions.Length == 0), end.name);
            }

            //印はコントローラーに残さない（アプリの SDK の版に依らず読めるように）
            Assert.IsFalse(AllStates(sit).Any(s => s.behaviours.OfType<CompanionEndState>().Any()));

            //入れ子を抜けたら、この中身を抜ける
            var nested = sit.stateMachines.Single().stateMachine;
            Assert.IsTrue(sit.GetStateMachineTransitions(nested).Any(t => t.isExit));

            Assert.IsTrue(result.Controller.parameters.Any(p => p.name == "MyParam" && p.type == AnimatorControllerParameterType.Float));
            Assert.IsTrue(result.Controller.parameters.Single(p => p.name == CompanionAnimatorParameters.GroundAction).type == AnimatorControllerParameterType.Int);
            //予約名を違う型で作ったら警告する。同じ型で条件に使うのはよい
            Assert.IsTrue(HasIssue(result, CharacterPackageErrorCodes.AnimReservedParameterType, true, CompanionAnimatorParameters.GroundAction));
            Assert.IsFalse(result.Issues.Any(i => i.detail.Contains(CompanionAnimatorParameters.IsSpeaking)));
            Assert.IsTrue(HasIssue(result, CharacterPackageErrorCodes.WarnAnyStateRemoved, false));
            Assert.IsTrue(result.HasErrors);
        }

        [Test]
        public void FromController_WithoutEndStates_LeavesToExit()
        {
            var settings = new CompanionControllerBuilder.Settings();
            settings.Contents[CompanionAnimatorState.Sit] = CompanionStateContent.FromController(CreateSourceController(withEndStates: false));
            var a = Machine(CompanionControllerBuilder.Build(OutputPath, settings).Controller, CompanionAnimatorState.Sit).defaultState;

            //印のない状態への線は作者の遷移のまま（行動が変わる条件を足さない）
            var toEndA = a.transitions.Single(t => t.destinationState != null && t.destinationState.name == "EndA");
            Assert.AreEqual(0, toEndA.conditions.Length);
            Assert.IsTrue(a.transitions.Any(t => t.isExit && HasCondition(t, CompanionAnimatorParameters.GroundAction, AnimatorConditionMode.NotEqual)));
        }

        [Test]
        public void FromController_LandingWithoutEndState_LeavesWhenFirstStateEnds()
        {
            var settings = new CompanionControllerBuilder.Settings();
            settings.Contents[CompanionAnimatorState.Landing] = CompanionStateContent.FromController(CreateSourceController(withEndStates: false));
            var landing = Machine(CompanionControllerBuilder.Build(OutputPath, settings).Controller, CompanionAnimatorState.Landing);

            Assert.IsTrue(landing.defaultState.transitions.Any(t => t.isExit && t.hasExitTime && t.conditions.Length == 0));
        }

        [Test]
        public void FromController_LandingWithEndStates_KeepsAuthoredTransitions()
        {
            var settings = new CompanionControllerBuilder.Settings();
            settings.Contents[CompanionAnimatorState.Landing] = CompanionStateContent.FromController(CreateSourceController());
            var a = Machine(CompanionControllerBuilder.Build(OutputPath, settings).Controller, CompanionAnimatorState.Landing).defaultState;

            //着地には行動が変わる条件がない。最初の状態は作者の線で終わりの状態へ進み、そこで動きが終わったら抜ける
            Assert.IsFalse(a.transitions.Any(t => t.isExit && t.hasExitTime && t.conditions.Length == 0));
            Assert.IsTrue(a.transitions.Single(t => t.destinationState != null && t.destinationState.name == "EndA").hasExitTime);
        }

        AnimatorController CreateLayerSource(string name, AnimationClip clip, AvatarMask mask = null)
        {
            var source = AnimatorController.CreateAnimatorControllerAtPath($"{Folder}/{name}.controller");
            if (mask != null)
            {
                var sourceLayers = source.layers;
                sourceLayers[0].avatarMask = mask;
                source.layers = sourceLayers;
            }
            source.AddParameter("LayerParam", AnimatorControllerParameterType.Bool);
            var root = source.layers[0].stateMachine;
            var rest = root.AddState("Rest");
            var act = root.AddState("Act");
            act.motion = clip;
            act.AddStateMachineBehaviour<CompanionEndState>();
            root.defaultState = rest;
            root.AddAnyStateTransition(act).AddCondition(AnimatorConditionMode.If, 0, CompanionAnimatorParameters.IsSpeaking);
            return source;
        }

        [Test]
        public void Layers_AreAddedInOrderAsOverride()
        {
            var mask = new AvatarMask { name = "Hands" };
            AssetDatabase.CreateAsset(mask, Folder + "/Hands.mask");
            var settings = new CompanionControllerBuilder.Settings();
            //足す順と関係なく、ベース → ジェスチャー → 表情の順に重ねる。マスクは作者のベースレイヤーのもの
            settings.Layers[CompanionLayerSlot.Expression] = CompanionLayerContent.FromController(CreateLayerSource("Face", null));
            settings.Layers[CompanionLayerSlot.Gesture] = CompanionLayerContent.FromController(CreateLayerSource("Wave", Clip("WaveClip"), mask));
            var controller = CompanionControllerBuilder.Build(OutputPath, settings).Controller;

            var layers = controller.layers;
            Assert.AreEqual(3, layers.Length);
            Assert.AreEqual(CompanionLayerSlot.Gesture.ToString(), layers[1].name);
            Assert.AreEqual(CompanionLayerSlot.Expression.ToString(), layers[2].name);
            Assert.AreEqual(mask, layers[1].avatarMask);
            Assert.IsNull(layers[2].avatarMask);
            foreach (var layer in new[] { layers[1], layers[2] })
            {
                Assert.AreEqual(AnimatorLayerBlendingMode.Override, layer.blendingMode);
                Assert.AreEqual(1f, layer.defaultWeight);
                //レイヤーの中の Any State はそのレイヤーにだけ効くので残す
                Assert.AreEqual(1, layer.stateMachine.anyStateTransitions.Length);
                Assert.AreEqual("Rest", layer.stateMachine.defaultState.name);
                Assert.IsFalse(AllStates(layer.stateMachine).Any(s => s.behaviours.OfType<CompanionEndState>().Any()));
                Assert.IsFalse(layer.stateMachine.behaviours.OfType<CompanionStateSignal>().Any());
            }
            Assert.IsTrue(controller.parameters.Any(p => p.name == "LayerParam"));
            //ステートマシンがアセットに保存されている（再読み込みで消えない）
            Assert.IsTrue(AssetDatabase.Contains(layers[1].stateMachine));
        }

        [Test]
        public void Layer_WarnsStateWithNoWayOut()
        {
            //Any State → Act だけで、Act から戻る遷移がない（クリックで入ったまま止まる）
            var deadEnd = CreateLayerSource("DeadEnd", Clip("WaveClip"));
            var settings = new CompanionControllerBuilder.Settings();
            settings.Layers[CompanionLayerSlot.Gesture] = CompanionLayerContent.FromController(deadEnd);
            var result = CompanionControllerBuilder.Build(OutputPath, settings);
            Assert.IsTrue(HasIssue(result, CharacterPackageErrorCodes.WarnLayerDeadEnd, false, "Act"));
            //既定の状態（何もしない状態）は、出る遷移がなくてもよい
            Assert.IsFalse(HasIssue(result, CharacterPackageErrorCodes.WarnLayerDeadEnd, false, "Rest"));

            //Act から Rest へ戻る遷移があれば警告しない
            var returning = CreateLayerSource("Returning", Clip("WaveClip"));
            var states = returning.layers[0].stateMachine.states;
            var act = states.Single(s => s.state.name == "Act").state;
            act.AddTransition(states.Single(s => s.state.name == "Rest").state).hasExitTime = true;
            settings.Layers[CompanionLayerSlot.Gesture] = CompanionLayerContent.FromController(returning);
            result = CompanionControllerBuilder.Build(OutputPath, settings);
            Assert.IsFalse(HasIssue(result, CharacterPackageErrorCodes.WarnLayerDeadEnd, false));
        }

        [Test]
        public void ExpressionLayer_WarnsClipsThatMoveMoreThanBlendShapes()
        {
            var boneClip = Clip("BoneClip");
            boneClip.SetCurve("Head", typeof(Transform), "localPosition.y", AnimationCurve.Constant(0f, 1f, 0f));
            var faceClip = Clip("FaceClip");
            faceClip.SetCurve("Face", typeof(SkinnedMeshRenderer), "blendShape.Smile", AnimationCurve.Constant(0f, 1f, 100f));

            var source = CreateLayerSource("Face", boneClip);
            source.layers[0].stateMachine.AddState("Smile").motion = faceClip;
            var settings = new CompanionControllerBuilder.Settings();
            settings.Layers[CompanionLayerSlot.Expression] = CompanionLayerContent.FromController(source);
            var result = CompanionControllerBuilder.Build(OutputPath, settings);

            Assert.IsTrue(HasIssue(result, CharacterPackageErrorCodes.WarnExpressionMovesBones, false, "BoneClip"));
            Assert.IsTrue(result.Issues.Single(i => i.code == CharacterPackageErrorCodes.WarnExpressionMovesBones).detail.StartsWith("[Expression]"));
            Assert.IsFalse(result.Issues.Any(i => i.detail.Contains("FaceClip")));
            Assert.IsFalse(result.HasErrors);
        }

        [Test]
        public void FromController_BehaviourOutsideTheSdk_IsAnErrorAndNotCopied()
        {
            var source = CreateSourceController(withEndStates: false);
            source.layers[0].stateMachine.states.Single(s => s.state.name == "B").state.AddStateMachineBehaviour<ForeignStateMachineBehaviour>();
            var settings = new CompanionControllerBuilder.Settings();
            settings.Contents[CompanionAnimatorState.Idle] = CompanionStateContent.FromController(source);
            var result = CompanionControllerBuilder.Build(OutputPath, settings);

            Assert.IsTrue(HasIssue(result, CharacterPackageErrorCodes.AnimUnsupportedBehaviour, true, nameof(ForeignStateMachineBehaviour)));
            var idle = Machine(result.Controller, CompanionAnimatorState.Idle);
            Assert.IsFalse(AllStates(idle).Any(s => s.behaviours.OfType<ForeignStateMachineBehaviour>().Any()));
            //MatieCoreSDK のものは複製する
            Assert.IsTrue(AllStates(idle).Any(s => s.behaviours.OfType<SetCharacterYOffset>().Any()));
        }

        [Test]
        public void FromController_WalkStatesAreTagged()
        {
            var settings = new CompanionControllerBuilder.Settings();
            settings.Contents[CompanionAnimatorState.Walk] = CompanionStateContent.FromController(CreateSourceController());
            var walk = Machine(CompanionControllerBuilder.Build(OutputPath, settings).Controller, CompanionAnimatorState.Walk);

            Assert.IsTrue(AllStates(walk).All(s => s.tag == CompanionAnimatorParameters.WalkStateTag));
        }

        [Test]
        public void Build_EmotionClips_AddTheEmotionLayerOnTopWithADirectTree()
        {
            var looping = Clip("Smile");
            var settings = AnimationUtility.GetAnimationClipSettings(looping);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(looping, settings);
            var once = Clip("Surprise");

            var buildSettings = new CompanionControllerBuilder.Settings();
            buildSettings.EmotionClips["happy"] = looping;
            buildSettings.EmotionClips["surprised"] = once;
            buildSettings.EmotionClips["sad"] = null;
            var controller = CompanionControllerBuilder.Build(OutputPath, buildSettings).Controller;

            var layer = controller.layers.Last();
            Assert.AreEqual(CompanionAnimatorParameters.EmotionLayer, layer.name);
            Assert.AreEqual(AnimatorLayerBlendingMode.Override, layer.blendingMode);
            Assert.AreEqual(0f, layer.defaultWeight);
            Assert.IsNull(layer.avatarMask);

            var state = layer.stateMachine.defaultState;
            Assert.IsTrue(state.writeDefaultValues);
            var tree = (BlendTree)state.motion;
            Assert.AreEqual(BlendTreeType.Direct, tree.blendType);
            CollectionAssert.AreEqual(new[] { CompanionAnimatorParameters.EmotionHappy, CompanionAnimatorParameters.EmotionSurprised },
                tree.children.Select(c => c.directBlendParameter));

            //ループするクリップはそのまま、しないクリップはループする複製をコントローラーに入れる
            Assert.AreSame(looping, tree.children[0].motion);
            var copy = (AnimationClip)tree.children[1].motion;
            Assert.AreNotSame(once, copy);
            Assert.IsTrue(AnimationUtility.GetAnimationClipSettings(copy).loopTime);
            Assert.AreEqual(OutputPath, AssetDatabase.GetAssetPath(copy));
            Assert.IsTrue(AssetDatabase.Contains(tree));
            Assert.IsTrue(AssetDatabase.Contains(layer.stateMachine));
        }

        [Test]
        public void Build_WithoutEmotionClips_HasNoEmotionLayer()
        {
            var controller = CompanionControllerBuilder.Build(OutputPath, new CompanionControllerBuilder.Settings()).Controller;

            Assert.IsFalse(controller.layers.Any(l => l.name == CompanionAnimatorParameters.EmotionLayer));
            Assert.IsTrue(controller.parameters.Any(p => p.name == CompanionAnimatorParameters.EmotionHappy && p.type == AnimatorControllerParameterType.Float));
        }

        [Test]
        public void FaceRunner_DrivesTheEmotionLayerOfABuiltController()
        {
            var buildSettings = new CompanionControllerBuilder.Settings();
            buildSettings.EmotionClips["happy"] = Clip("Smile");
            buildSettings.EmotionClips["angry"] = Clip("Angry");
            var controller = CompanionControllerBuilder.Build(OutputPath, buildSettings).Controller;

            var root = new GameObject("Root");
            try
            {
                var animator = root.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.Update(0f);
                var runner = root.AddComponent<CompanionFaceRunner>();
                var warnings = new List<string>();
                runner.Initialize(new CompanionFaceData { emotions = new List<string> { "happy", "angry", "sad" } }, animator, warnings);

                //sad はデータにあってもクリップがない（パラメーターはあるがレイヤーに子がない）ので、ここでは区別しない
                Assert.IsTrue(runner.HasExpressions, string.Join("\n", warnings));
                runner.SetEmotion(new CompanionEmotionScores { happy = 0.3f, angry = 0.1f, neutral = 0.6f });
                runner.Step(10f);

                Assert.AreEqual(0.4f, runner.EmotionLayerWeight, 1e-3f);
                int layer = animator.GetLayerIndex(CompanionAnimatorParameters.EmotionLayer);
                Assert.AreEqual(0.4f, animator.GetLayerWeight(layer), 1e-3f);
                Assert.AreEqual(0.75f, animator.GetFloat(CompanionAnimatorParameters.EmotionHappy), 1e-3f);
                Assert.AreEqual(0.25f, animator.GetFloat(CompanionAnimatorParameters.EmotionAngry), 1e-3f);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}

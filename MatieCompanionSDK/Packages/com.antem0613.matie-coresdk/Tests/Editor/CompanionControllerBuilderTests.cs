using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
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
            Assert.IsTrue(controller.parameters.Any(p => p.name == CompanionDefaultMotions.IdleIndex));
        }

        AnimatorController CreateSourceController()
        {
            var source = AnimatorController.CreateAnimatorControllerAtPath(Folder + "/Source.controller");
            source.AddParameter("MyParam", AnimatorControllerParameterType.Float);
            source.AddParameter(CompanionAnimatorParameters.GroundAction, AnimatorControllerParameterType.Bool);
            source.AddParameter(CompanionAnimatorParameters.IsSpeaking, AnimatorControllerParameterType.Bool);
            var root = source.layers[0].stateMachine;
            var a = root.AddState("A");
            a.motion = Clip("ClipA");
            a.AddStateMachineBehaviour<SetCharacterYOffset>().yOffset = -0.3f;
            var b = root.AddState("B");
            var end = root.AddState("End");
            root.defaultState = a;
            var ab = a.AddTransition(b);
            ab.hasExitTime = true;
            ab.exitTime = 0.8f;
            root.AddAnyStateTransition(b);
            var nested = root.AddStateMachine("Nested");
            nested.AddState("C");
            return source;
        }

        [Test]
        public void FromController_CopiesContentAndAddsLeaveTransitionsFirst()
        {
            var source = CreateSourceController();
            var settings = new CompanionControllerBuilder.Settings();
            settings.Contents[CompanionAnimatorState.Sit] = CompanionStateContent.FromController(source, "End");
            var result = CompanionControllerBuilder.Build(OutputPath, settings);
            var sit = Machine(result.Controller, CompanionAnimatorState.Sit);

            var a = sit.states.Single(s => s.state.name == "A").state;
            var end = sit.states.Single(s => s.state.name == "End").state;
            Assert.AreEqual(a, sit.defaultState);
            Assert.AreEqual(-0.3f, a.behaviours.OfType<SetCharacterYOffset>().Single().yOffset);

            //割り込み（掴まれ・落下）はすぐ Exit へ、行動が変わったら終わりの状態へ。作者の遷移は最後
            var transitions = a.transitions;
            Assert.IsTrue(transitions[0].isExit && HasCondition(transitions[0], CompanionAnimatorParameters.IsGrabbed, AnimatorConditionMode.If));
            Assert.IsTrue(transitions[1].isExit && HasCondition(transitions[1], CompanionAnimatorParameters.IsFalling, AnimatorConditionMode.If));
            Assert.AreEqual(end, transitions[2].destinationState);
            Assert.IsTrue(HasCondition(transitions[2], CompanionAnimatorParameters.GroundAction, AnimatorConditionMode.NotEqual));
            Assert.AreEqual("B", transitions.Last().destinationState.name);
            Assert.AreEqual(0.8f, transitions.Last().exitTime, 1e-4f);

            //終わりの状態は、動きが終わったら抜ける
            Assert.IsTrue(end.transitions.Any(t => t.isExit && t.hasExitTime && t.conditions.Length == 0));

            //入れ子を抜けたら、この中身を抜ける
            var nested = sit.stateMachines.Single().stateMachine;
            Assert.IsTrue(sit.GetStateMachineTransitions(nested).Any(t => t.isExit));

            Assert.IsTrue(result.Controller.parameters.Any(p => p.name == "MyParam" && p.type == AnimatorControllerParameterType.Float));
            Assert.IsTrue(result.Controller.parameters.Single(p => p.name == CompanionAnimatorParameters.GroundAction).type == AnimatorControllerParameterType.Int);
            //予約名を違う型で作ったら警告する。同じ型で条件に使うのはよい
            Assert.IsTrue(result.Warnings.Any(w => w.Contains("reserved") && w.Contains(CompanionAnimatorParameters.GroundAction)));
            Assert.IsFalse(result.Warnings.Any(w => w.Contains(CompanionAnimatorParameters.IsSpeaking)));
            Assert.IsTrue(result.Warnings.Any(w => w.Contains("Any State")));
        }

        [Test]
        public void FromController_LandingWithoutEndState_LeavesWhenFirstStateEnds()
        {
            var source = CreateSourceController();
            var settings = new CompanionControllerBuilder.Settings();
            settings.Contents[CompanionAnimatorState.Landing] = CompanionStateContent.FromController(source);
            var landing = Machine(CompanionControllerBuilder.Build(OutputPath, settings).Controller, CompanionAnimatorState.Landing);

            Assert.IsTrue(landing.defaultState.transitions.Any(t => t.isExit && t.hasExitTime && t.conditions.Length == 0));
        }

        [Test]
        public void FromController_WalkStatesAreTagged()
        {
            var settings = new CompanionControllerBuilder.Settings();
            settings.Contents[CompanionAnimatorState.Walk] = CompanionStateContent.FromController(CreateSourceController());
            var walk = Machine(CompanionControllerBuilder.Build(OutputPath, settings).Controller, CompanionAnimatorState.Walk);

            Assert.IsTrue(AllStates(walk).All(s => s.tag == CompanionAnimatorParameters.WalkStateTag));
        }
    }
}

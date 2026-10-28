using System.Linq;
using Antem0613.MatieCoreSDK;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// アニメーションの設定のマージ（CompanionControllerMerger）のテスト
/// </summary>
class CompanionControllerMergerTests
{
    const string Folder = "Assets/MatieCompanionSDKTestTemp";
    const string OutputPath = Folder + "/Merged.controller";

    GameObject _character;

    [SetUp]
    public void SetUp()
    {
        AssetDatabase.DeleteAsset(Folder);
        AssetDatabase.CreateFolder("Assets", "MatieCompanionSDKTestTemp");
        _character = new GameObject("Character", typeof(Animator), typeof(CompanionAnimationSettings));
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(_character);
        AssetDatabase.DeleteAsset(Folder);
    }

    static AnimatorStateMachine Machine(AnimatorController controller, CompanionAnimatorState slot)
    {
        return controller.layers[0].stateMachine.stateMachines.Single(m => m.stateMachine.name == slot.ToString()).stateMachine;
    }

    [Test]
    public void Build_UsesTheControllerSetForTheState()
    {
        var source = AnimatorController.CreateAnimatorControllerAtPath(Folder + "/MySit.controller");
        var loop = source.layers[0].stateMachine.AddState("MySitLoop");
        var standUp = source.layers[0].stateMachine.AddState("StandUp");
        standUp.AddStateMachineBehaviour<CompanionEndState>();
        loop.AddTransition(standUp);
        var settings = _character.GetComponent<CompanionAnimationSettings>();
        settings.sit.controller = source;

        var result = CompanionControllerMerger.Build(settings, isHumanoid: true, OutputPath);

        var sit = Machine(result.Controller, CompanionAnimatorState.Sit);
        CollectionAssert.AreEquivalent(new[] { "MySitLoop", "StandUp" }, sit.states.Select(s => s.state.name));
        var leave = sit.defaultState.transitions.Single(t => t.destinationState != null && t.destinationState.name == "StandUp");
        Assert.IsTrue(leave.conditions.Any(c => c.parameter == CompanionAnimatorParameters.GroundAction));
        //指定しなかった待機は既定の中身（Hub がある）
        Assert.IsTrue(Machine(result.Controller, CompanionAnimatorState.Idle).states.Any(s => s.state.name == "Hub"));
    }

    [Test]
    public void Build_OverrideController_FallsBackToDefaultWithWarning()
    {
        var source = AnimatorController.CreateAnimatorControllerAtPath(Folder + "/Base.controller");
        var overrideController = new AnimatorOverrideController(source) { name = "Override" };
        var settings = _character.GetComponent<CompanionAnimationSettings>();
        settings.walk.controller = overrideController;

        var result = CompanionControllerMerger.Build(settings, isHumanoid: true, OutputPath);

        Assert.IsTrue(result.Issues.Any(i => i.code == CharacterPackageErrorCodes.AnimOverrideController && i.isError));
        Assert.IsTrue(result.HasErrors);
        Assert.AreEqual(1, Machine(result.Controller, CompanionAnimatorState.Walk).states.Length);
    }

    [Test]
    public void Build_AddsGestureLayerWithMask()
    {
        var source = AnimatorController.CreateAnimatorControllerAtPath(Folder + "/Wave.controller");
        source.layers[0].stateMachine.AddState("Rest");
        var mask = new AvatarMask { name = "Hands" };
        AssetDatabase.CreateAsset(mask, Folder + "/Hands.mask");
        var sourceLayers = source.layers;
        sourceLayers[0].avatarMask = mask;
        source.layers = sourceLayers;
        var settings = _character.GetComponent<CompanionAnimationSettings>();
        settings.gesture.controller = source;

        var layers = CompanionControllerMerger.Build(settings, isHumanoid: true, OutputPath).Controller.layers;

        Assert.AreEqual(2, layers.Length);
        Assert.AreEqual("Gesture", layers[1].name);
        Assert.AreEqual(mask, layers[1].avatarMask);
    }

    [Test]
    public void Build_Generic_DefaultContentsHaveNoMotion()
    {
        var result = CompanionControllerMerger.Build(null, isHumanoid: false, OutputPath);

        //指定しなかった状態は動きがない（警告にまとめる）
        var noMotion = result.Issues.Single(i => i.code == CharacterPackageErrorCodes.WarnGenericStateNoMotion);
        Assert.IsFalse(noMotion.isError);
        StringAssert.Contains(CompanionAnimatorState.Walk.ToString(), noMotion.detail);
        //Generic では既定のクリップを探さないので、見つからない警告は出さない
        Assert.IsFalse(result.Issues.Any(i => i.code == CharacterPackageErrorCodes.WarnDefaultClipMissing));

        var walk = Machine(result.Controller, CompanionAnimatorState.Walk);
        Assert.IsTrue(walk.states.All(s => s.state.motion == null));
    }
}

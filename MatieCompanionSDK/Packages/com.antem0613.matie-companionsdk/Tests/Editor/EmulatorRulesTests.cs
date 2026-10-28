using Antem0613.MatieCompanionSDK.Emulator;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// エミュレーターの互換コンポーネントの計算（EmulatorRules）のテスト。アプリの CompanionCharacter と同じ結果になること
/// </summary>
class EmulatorRulesTests
{
    const float Ground = 1000f;
    const float Grounded = 0.5f;

    [Test]
    public void FindSupport_WithoutWindows_IsTheTaskbar()
    {
        var support = EmulatorRules.FindSupport(new Vector2(500f, 300f), new Rect[0], Ground, Grounded);

        Assert.AreEqual(EmulatorSurface.Taskbar, support.Surface);
        Assert.AreEqual(700f, support.Distance, 1e-4f);
        Assert.AreEqual(-1, support.WindowIndex);
    }

    [Test]
    public void FindSupport_PicksTheNearestWindowTopBelowTheFeet()
    {
        var windows = new[]
        {
            new Rect(400f, 800f, 300f, 150f), //手前。遠い
            new Rect(300f, 500f, 400f, 300f), //奥。近い
            new Rect(0f, 200f, 300f, 300f),   //足元の X にない
        };

        var support = EmulatorRules.FindSupport(new Vector2(500f, 300f), windows, Ground, Grounded);

        Assert.AreEqual(EmulatorSurface.WindowTop, support.Surface);
        Assert.AreEqual(1, support.WindowIndex);
        Assert.AreEqual(200f, support.Distance, 1e-4f);
    }

    [Test]
    public void FindSupport_SkipsWindowsAboveTheFeetSmallOnesAndHiddenTops()
    {
        var windows = new[]
        {
            new Rect(450f, 480f, 200f, 200f), //手前。奥のウィンドウの上端（y=500）を足元の X で隠す
            new Rect(300f, 500f, 400f, 300f),
            new Rect(480f, 600f, 40f, 40f),   //小さすぎる
            new Rect(300f, 200f, 400f, 300f), //上端が足元より上
        };

        var support = EmulatorRules.FindSupport(new Vector2(500f, 300f), windows, Ground, Grounded);

        //隠れていない手前のウィンドウの上端（y=480）に着地する
        Assert.AreEqual(0, support.WindowIndex);
        Assert.AreEqual(180f, support.Distance, 1e-4f);
        Assert.IsTrue(EmulatorRules.IsTopEdgeHidden(windows, 1, 500f));
    }

    [Test]
    public void FindSupport_WindowBelowTheTaskbarIsIgnored()
    {
        var windows = new[] { new Rect(300f, 1010f, 400f, 300f) };

        var support = EmulatorRules.FindSupport(new Vector2(500f, 300f), windows, Ground, Grounded);

        Assert.AreEqual(EmulatorSurface.Taskbar, support.Surface);
    }

    [Test]
    public void NextFallSpeed_IsCappedByTheMaximum()
    {
        Assert.AreEqual(28f, EmulatorRules.NextFallSpeed(0f, 2800f, 6000f, 0.01f), 1e-4f);
        Assert.AreEqual(6000f, EmulatorRules.NextFallSpeed(5990f, 2800f, 6000f, 0.1f), 1e-4f);
    }

    [Test]
    public void PickNextAction_SkipsTheCurrentActionAndZeroWeights()
    {
        //待機中は、待機を選ばない。歩きの重みが 0 なら座り
        Assert.AreEqual(EmulatorGroundAction.Sit, EmulatorRules.PickNextAction(EmulatorGroundAction.Idle, false, 1f, 0f, 1f, 0.1f));
        //重みの比で選ぶ（歩き 1、座り 3 で 0.2 は歩き）
        Assert.AreEqual(EmulatorGroundAction.Walk, EmulatorRules.PickNextAction(EmulatorGroundAction.Idle, false, 1f, 1f, 3f, 0.2f));
        Assert.AreEqual(EmulatorGroundAction.Sit, EmulatorRules.PickNextAction(EmulatorGroundAction.Idle, false, 1f, 1f, 3f, 0.3f));
        //選べるものがなければ待機
        Assert.AreEqual(EmulatorGroundAction.Idle, EmulatorRules.PickNextAction(EmulatorGroundAction.Sit, false, 0f, 0f, 1f, 0.5f));
        //ウィンドウの上では座りだけ
        Assert.AreEqual(EmulatorGroundAction.Sit, EmulatorRules.PickNextAction(EmulatorGroundAction.Idle, true, 1f, 1f, 0f, 0.1f));
    }

    [Test]
    public void PickWalkTargetX_TurnsBackNearTheEdge()
    {
        //右端の近くで右へ行こうとすると、ほとんど動けないので左へ
        float target = EmulatorRules.PickWalkTargetX(1790f, 120f, 1800f, 300f, 1, 120f);
        Assert.AreEqual(1490f, target, 1e-4f);

        //十分動けるならそのまま
        Assert.AreEqual(1300f, EmulatorRules.PickWalkTargetX(1000f, 120f, 1800f, 300f, 1, 120f), 1e-4f);
    }

    [Test]
    public void CharacterWindowSize_IsTheStartupSizeTimesTwiceTheScale_UpToTheScreen()
    {
        var screen = new Vector2(1920f, 1080f);
        Assert.AreEqual(new Vector2(500f, 600f), EmulatorRules.CharacterWindowSize(new Vector2(1000f, 1200f), 0.25f, screen));
        //Windows は画面より大きくしない（縦横それぞれ）
        Assert.AreEqual(new Vector2(1000f, 1080f), EmulatorRules.CharacterWindowSize(new Vector2(1000f, 1200f), 0.5f, screen));
        Assert.AreEqual(new Vector2(1920f, 1080f), EmulatorRules.CharacterWindowSize(new Vector2(1000f, 1200f), 1f, screen));
    }
}

using System.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>キャラクター設定のウィンドウで Target Model を選んだときに、足りないコンポーネントを付ける（CompanionCharacterSetup）</summary>
public class CompanionCharacterSetupTests
{
    GameObject _root;

    [SetUp]
    public void SetUp() => _root = new GameObject("Root");

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(_root);

    [Test]
    public void SetupMissing_AddsAllComponentsToBareObject()
    {
        var added = CompanionCharacterSetup.SetupMissing(_root);

        Assert.IsNotNull(_root.GetComponent<Animator>());
        Assert.IsNotNull(_root.GetComponent<CompanionDescripter>());
        Assert.IsNotNull(_root.GetComponent<CompanionAnimationSettings>());
        Assert.IsNotNull(_root.GetComponentInChildren<CompanionFace>(true));
        var sides = _root.GetComponentsInChildren<SpeechBubbleAnchor>(true).Select(a => a.side).OrderBy(s => s).ToArray();
        CollectionAssert.AreEquivalent(new[] { SpeechBubbleAnchor.AnchorSide.Left, SpeechBubbleAnchor.AnchorSide.Right }, sides);
        CollectionAssert.AreEqual(
            new[] { nameof(Animator), nameof(CompanionDescripter), nameof(CompanionAnimationSettings), nameof(SpeechBubbleAnchor), nameof(CompanionFace) },
            added);
    }

    [Test]
    public void SetupMissing_KeepsExistingComponents()
    {
        _root.AddComponent<Animator>();
        var descriptor = _root.AddComponent<CompanionDescripter>();
        var settings = _root.AddComponent<CompanionAnimationSettings>();
        var anchor = new GameObject("Anchor").AddComponent<SpeechBubbleAnchor>();
        anchor.transform.SetParent(_root.transform, false);
        anchor.side = SpeechBubbleAnchor.AnchorSide.Both;
        var face = _root.AddComponent<CompanionFace>();

        var added = CompanionCharacterSetup.SetupMissing(_root);

        CollectionAssert.IsEmpty(added);
        Assert.AreSame(descriptor, _root.GetComponent<CompanionDescripter>());
        Assert.AreSame(settings, _root.GetComponent<CompanionAnimationSettings>());
        Assert.AreSame(face, _root.GetComponentInChildren<CompanionFace>(true));
        Assert.AreEqual(1, _root.GetComponentsInChildren<SpeechBubbleAnchor>(true).Length, "左右対称の基準点があれば分けない（インスペクターのセットアップに任せる）");
    }
}

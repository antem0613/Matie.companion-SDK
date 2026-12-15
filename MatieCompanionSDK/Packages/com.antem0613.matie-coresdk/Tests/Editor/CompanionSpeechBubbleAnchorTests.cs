using NUnit.Framework;
using UnityEngine;

namespace Antem0613.MatieCoreSDK.Editor.Tests
{
    /// <summary>
    /// 吹き出しの基準点の位置（spec/sdk.md §2.7）。アプリとエミュレーターが同じ計算を使う
    /// </summary>
    public class CompanionSpeechBubbleAnchorTests
    {
        [Test]
        public void GetWorldPosition_FollowsRootPositionAndScaleButNotRotation()
        {
            var root = new GameObject("Root").transform;
            try
            {
                root.SetPositionAndRotation(new Vector3(1f, -2f, 0f), Quaternion.Euler(0f, 90f, 0f));
                root.localScale = Vector3.one * 1.5f;
                var anchor = new CompanionSpeechBubbleAnchor { enabled = true, offset = new Vector3(0.2f, 1.6f, 0f) };

                var position = anchor.GetWorldPosition(root);

                Assert.That(Vector3.Distance(new Vector3(1.3f, 0.4f, 0f), position), Is.LessThan(1e-4f));
            }
            finally
            {
                Object.DestroyImmediate(root.gameObject);
            }
        }

        [Test]
        public void SingleAnchorOf15_IsUsedAsMirroredPair()
        {
            //1.5 の基準点は、ルートの正中面で左右対称の組として使う。画面の左はルートの +X の側
            var data = JsonUtility.FromJson<CompanionCharacterData>(
                "{\"schemaVersion\":\"1.5\",\"speechBubbleAnchor\":{\"enabled\":true,\"offset\":{\"x\":-0.1,\"y\":1.6,\"z\":0.0}}}");
            var anchor = data.speechBubbleAnchor;

            Assert.IsTrue(anchor.TryGetSideOffset(CompanionBubbleSide.Left, out var left));
            Assert.IsTrue(anchor.TryGetSideOffset(CompanionBubbleSide.Right, out var right));
            Assert.AreEqual(new Vector3(0.1f, 1.6f, 0f), left);
            Assert.AreEqual(new Vector3(-0.1f, 1.6f, 0f), right);
        }

        [Test]
        public void OneSideOnly_HasOnlyThatSide()
        {
            var anchor = new CompanionSpeechBubbleAnchor();
            anchor.SetSide(CompanionBubbleSide.Right, new Vector3(-0.2f, 1.5f, 0f));

            Assert.IsTrue(anchor.enabled);
            Assert.IsTrue(anchor.HasSide(CompanionBubbleSide.Right));
            Assert.IsFalse(anchor.HasSide(CompanionBubbleSide.Left));
            //古いアプリのための 1.5 の基準点にも入れる
            Assert.AreEqual(new Vector3(-0.2f, 1.5f, 0f), anchor.offset);
        }

        [Test]
        public void BothSides_OffsetIsTheMiddle_AndWorldPositionUsesEachSide()
        {
            var root = new GameObject("Root").transform;
            try
            {
                root.position = new Vector3(1f, 0f, 0f);
                root.localScale = Vector3.one * 2f;
                var anchor = new CompanionSpeechBubbleAnchor();
                anchor.SetSide(CompanionBubbleSide.Left, new Vector3(0.3f, 1.5f, 0f));
                anchor.SetSide(CompanionBubbleSide.Right, new Vector3(-0.1f, 1.7f, 0f));

                Assert.That(Vector3.Distance(new Vector3(0.1f, 1.6f, 0f), anchor.offset), Is.LessThan(1e-4f));
                Assert.IsTrue(anchor.TryGetSideWorldPosition(root, CompanionBubbleSide.Left, out var left));
                Assert.IsTrue(anchor.TryGetSideWorldPosition(root, CompanionBubbleSide.Right, out var right));
                Assert.That(Vector3.Distance(new Vector3(1.6f, 3f, 0f), left), Is.LessThan(1e-4f));
                Assert.That(Vector3.Distance(new Vector3(0.8f, 3.4f, 0f), right), Is.LessThan(1e-4f));
            }
            finally
            {
                Object.DestroyImmediate(root.gameObject);
            }
        }

        [Test]
        public void Placement_OneSideOnly_AlwaysUsesThatSide()
        {
            Assert.AreEqual(CompanionBubbleSide.Right,
                CompanionBubblePlacement.Resolve(false, true, 1000f, 0f, 200f, 36f, CompanionBubbleSide.Left));
            Assert.AreEqual(CompanionBubbleSide.Left,
                CompanionBubblePlacement.Resolve(true, false, 0f, 1000f, 200f, 36f, CompanionBubbleSide.Right));
        }

        [Test]
        public void Placement_BothSides_PicksTheSideThatFits_ElseKeepsPrevious()
        {
            //左に入らなければ右
            Assert.AreEqual(CompanionBubbleSide.Right,
                CompanionBubblePlacement.Resolve(true, true, 100f, 500f, 200f, 36f, CompanionBubbleSide.Left));
            //両方に入るなら前の側のまま
            Assert.AreEqual(CompanionBubbleSide.Right,
                CompanionBubblePlacement.Resolve(true, true, 500f, 500f, 200f, 36f, CompanionBubbleSide.Right));
            //どちらにも入らなければ広い側。差が切り替えの幅より小さければ前の側のまま
            Assert.AreEqual(CompanionBubbleSide.Left,
                CompanionBubblePlacement.Resolve(true, true, 100f, 120f, 200f, 36f, CompanionBubbleSide.Left));
            Assert.AreEqual(CompanionBubbleSide.Right,
                CompanionBubblePlacement.Resolve(true, true, 100f, 150f, 200f, 36f, CompanionBubbleSide.Left));
        }

        [Test]
        public void OldDataHasNoAnchor()
        {
            //1.4 以前の companion_data には speechBubbleAnchor がない
            var data = JsonUtility.FromJson<CompanionCharacterData>("{\"schemaVersion\":\"1.4\",\"characterName\":\"A\"}");
            Assert.IsNotNull(data.speechBubbleAnchor);
            Assert.IsFalse(data.speechBubbleAnchor.enabled);
        }
    }
}

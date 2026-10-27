using NUnit.Framework;

namespace Antem0613.MatieCoreSDK.Editor.Tests
{
    /// <summary>
    /// 状態の中の動きの選び方（WeightedRandomPicker）と、パラメーターの予約名（CompanionAnimatorParameters）のテスト
    /// </summary>
    class WeightedRandomPickerTests
    {
        [Test]
        public void Pick_FollowsWeightsAndKeepsIndexMeaning()
        {
            var weights = new[] { 1f, 0f, 3f };
            Assert.AreEqual(0, WeightedRandomPicker.Pick(weights, 0f, -1, 0.1f));
            Assert.AreEqual(2, WeightedRandomPicker.Pick(weights, 0f, -1, 0.5f));
            Assert.AreEqual(2, WeightedRandomPicker.Pick(weights, 0f, -1, 0.99f));
        }

        [Test]
        public void Pick_StayWeightReturnsStay()
        {
            var weights = new[] { 1f, 1f };
            //合計 4（候補 1+1、とどまる 2）。0.6 以降はとどまる
            Assert.AreEqual(1, WeightedRandomPicker.Pick(weights, 2f, -1, 0.3f));
            Assert.AreEqual(WeightedRandomPicker.Stay, WeightedRandomPicker.Pick(weights, 2f, -1, 0.6f));
        }

        [Test]
        public void Pick_AvoidsExcluded()
        {
            var weights = new[] { 1f, 1f, 1f };
            for (float r = 0f; r < 1f; r += 0.05f)
            {
                Assert.AreNotEqual(1, WeightedRandomPicker.Pick(weights, 0f, 1, r));
            }
        }

        [Test]
        public void Pick_NoCandidate_ReturnsStay()
        {
            Assert.AreEqual(WeightedRandomPicker.Stay, WeightedRandomPicker.Pick(new float[0], 0f, -1, 0.5f));
            Assert.AreEqual(WeightedRandomPicker.Stay, WeightedRandomPicker.Pick(new[] { 1f }, 0f, 0, 0.5f));
            Assert.AreEqual(WeightedRandomPicker.Stay, WeightedRandomPicker.Pick(null, 0f, -1, 0.5f));
        }
    }

    class CompanionAnimatorParametersTests
    {
        [Test]
        public void IsReserved_MatchesAppParametersOnly()
        {
            Assert.IsTrue(CompanionAnimatorParameters.IsReserved("GroundAction"));
            Assert.IsTrue(CompanionAnimatorParameters.IsReserved("OnTalkedTo"));
            Assert.IsFalse(CompanionAnimatorParameters.IsReserved("IdleIndex"));
            Assert.IsFalse(CompanionAnimatorParameters.IsReserved("groundaction"));
            Assert.IsFalse(CompanionAnimatorParameters.IsReserved(null));
        }
    }
}

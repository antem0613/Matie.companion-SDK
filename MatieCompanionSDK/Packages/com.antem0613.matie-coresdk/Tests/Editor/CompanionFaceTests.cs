using System.Collections.Generic;
using Antem0613.MatieCoreSDK;
using NUnit.Framework;
using UnityEngine;

namespace Antem0613.MatieCoreSDK.Editor.Tests
{
    /// <summary>感情の強さ（CompanionEmotionScores）と、表情とリップシンクをシェイプキーで出すこと（CompanionFaceRunner）。DesktopAgent の spec/sdk.md §2.8</summary>
    public class CompanionFaceTests
    {
        GameObject _root;
        SkinnedMeshRenderer _face;
        Mesh _mesh;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("Root");
            var face = new GameObject("Face");
            face.transform.SetParent(_root.transform, false);
            _face = face.AddComponent<SkinnedMeshRenderer>();

            _mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.right, Vector3.up }, triangles = new[] { 0, 1, 2 } };
            var deltas = new Vector3[3];
            foreach (var name in new[] { "Smile", "Angry", "MTH_A", "MTH_I" }) _mesh.AddBlendShapeFrame(name, 100f, deltas, null, null);
            _face.sharedMesh = _mesh;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_root);
            Object.DestroyImmediate(_mesh);
        }

        static CompanionBlendShapeWeight Shape(string blendShape, float weight = 100f) =>
            new CompanionBlendShapeWeight { rendererPath = "Face", blendShape = blendShape, weight = weight };

        CompanionFaceData Data()
        {
            return new CompanionFaceData
            {
                expressions = new List<CompanionFaceExpression>
                {
                    new CompanionFaceExpression { emotion = "happy", shapes = new List<CompanionBlendShapeWeight> { Shape("Smile"), Shape("MTH_A", 30f) } },
                    new CompanionFaceExpression { emotion = "angry", shapes = new List<CompanionBlendShapeWeight> { Shape("Angry", 80f) } },
                },
                lipSync = new List<CompanionLipSyncShape>
                {
                    new CompanionLipSyncShape { phoneme = "A", shapes = new List<CompanionBlendShapeWeight> { Shape("MTH_A") } },
                    new CompanionLipSyncShape { phoneme = "I", shapes = new List<CompanionBlendShapeWeight> { Shape("MTH_I") } },
                },
            };
        }

        CompanionFaceRunner Runner(CompanionFaceData data, List<string> warnings = null)
        {
            var runner = _root.AddComponent<CompanionFaceRunner>();
            runner.Initialize(data, warnings);
            return runner;
        }

        float Weight(string name) => _face.GetBlendShapeWeight(_mesh.GetBlendShapeIndex(name));

        [Test]
        public void Scores_Normalized_ClampsAndScalesDownWhenTheSumIsOverOne()
        {
            var scores = new CompanionEmotionScores { happy = 0.9f, surprised = 0.9f, sad = -1f, angry = 0.2f };
            var normalized = scores.Normalized();

            Assert.AreEqual(0f, normalized.sad, 1e-5f);
            Assert.AreEqual(0.9f / 2f, normalized.happy, 1e-5f);
            Assert.AreEqual(0.2f / 2f, normalized.angry, 1e-5f);

            //合計が 1 以下ならそのまま
            var small = new CompanionEmotionScores { happy = 0.5f, relaxed = 0.3f }.Normalized();
            Assert.AreEqual(0.5f, small.happy, 1e-5f);
            Assert.AreEqual(0.3f, small.relaxed, 1e-5f);
        }

        [Test]
        public void Scores_FromPairs_IgnoresUnknownNamesAndReadsCaseInsensitively()
        {
            var scores = CompanionEmotionScores.FromPairs(new Dictionary<string, float> { { "Happy", 0.7f }, { "joy", 1f }, { "SAD", 0.1f } });

            Assert.AreEqual(0.7f, scores.happy, 1e-5f);
            Assert.AreEqual(0.1f, scores.sad, 1e-5f);
            Assert.AreEqual("happy", scores.Dominant());
            Assert.IsNull(CompanionEmotionScores.FromPairs(new Dictionary<string, float> { { "joy", 1f } }));
        }

        [Test]
        public void Runner_BlendsExpressionsByScore()
        {
            var runner = Runner(Data());
            runner.SetEmotion(new CompanionEmotionScores { happy = 0.5f, angry = 0.5f });
            runner.Step(10f);

            Assert.AreEqual(50f, Weight("Smile"), 0.01f);
            Assert.AreEqual(40f, Weight("Angry"), 0.01f);
            Assert.AreEqual(15f, Weight("MTH_A"), 0.01f);
        }

        [Test]
        public void Runner_MovesTowardTheTargetSmoothly_AndBackToNeutral()
        {
            var runner = Runner(Data());
            runner.SetEmotion(CompanionEmotionScores.Single("happy"));
            runner.Step(runner.emotionSmoothing);

            //時定数ぶんで約 63%
            Assert.AreEqual(100f * (1f - Mathf.Exp(-1f)), Weight("Smile"), 0.5f);

            runner.ResetEmotion();
            runner.Step(10f);
            Assert.AreEqual(0f, Weight("Smile"), 0.01f);
        }

        [Test]
        public void Runner_LipSyncUsesVolumeAndRatios_AndAddsToTheExpression()
        {
            var runner = Runner(Data());
            runner.SetEmotion(CompanionEmotionScores.Single("happy"));
            runner.SetLipSync(0.8f, new Dictionary<string, float> { { "A", 0.5f }, { "i", 0.5f }, { "S", 0.2f } });
            runner.Step(10f);

            //MTH_A は表情の 30 と口の 0.8 × 0.5 × 100 = 40 の和
            Assert.AreEqual(70f, Weight("MTH_A"), 0.01f);
            Assert.AreEqual(40f, Weight("MTH_I"), 0.01f);

            //和は 100 まで
            runner.SetLipSync(1f, new Dictionary<string, float> { { "A", 1f } });
            runner.Step(10f);
            Assert.AreEqual(100f, Weight("MTH_A"), 0.01f);

            runner.StopLipSync();
            runner.Step(10f);
            Assert.AreEqual(30f, Weight("MTH_A"), 0.01f);
            Assert.AreEqual(0f, Weight("MTH_I"), 0.01f);
        }

        [Test]
        public void Runner_ReportsMissingObjectsShapesAndNames()
        {
            var data = Data();
            data.expressions.Add(new CompanionFaceExpression { emotion = "joy", shapes = new List<CompanionBlendShapeWeight> { Shape("Smile") } });
            data.expressions.Add(new CompanionFaceExpression { emotion = "sad", shapes = new List<CompanionBlendShapeWeight> { Shape("Cry") } });
            data.lipSync.Add(new CompanionLipSyncShape { phoneme = "O", shapes = new List<CompanionBlendShapeWeight> { new CompanionBlendShapeWeight { rendererPath = "Body", blendShape = "MTH_O" } } });
            var warnings = new List<string>();

            var runner = Runner(data, warnings);

            Assert.AreEqual(3, warnings.Count, string.Join("\n", warnings));
            Assert.IsTrue(runner.HasExpressions);
            Assert.IsTrue(runner.HasLipSync);
            //同じシェイプキーは 1 つにまとめる（Smile・Angry・MTH_A・MTH_I）
            Assert.AreEqual(4, runner.ChannelCount);
        }

        [Test]
        public void CharacterData_FaceRoundTripsThroughJson()
        {
            var data = new CompanionCharacterData { face = Data() };
            var read = JsonUtility.FromJson<CompanionCharacterData>(JsonUtility.ToJson(data));

            Assert.AreEqual("1.7", read.schemaVersion);
            Assert.AreEqual(2, read.face.expressions.Count);
            Assert.AreEqual("MTH_A", read.face.lipSync[0].shapes[0].blendShape);

            //1.6 までのデータ（face なし）は空
            var old = JsonUtility.FromJson<CompanionCharacterData>("{\"schemaVersion\":\"1.6\"}");
            Assert.IsFalse(old.face.HasExpressions);
            Assert.IsFalse(old.face.HasLipSync);
        }
    }
}

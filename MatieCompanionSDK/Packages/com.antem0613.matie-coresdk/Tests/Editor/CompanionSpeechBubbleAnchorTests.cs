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
        public void OldDataHasNoAnchor()
        {
            //1.4 以前の companion_data には speechBubbleAnchor がない
            var data = JsonUtility.FromJson<CompanionCharacterData>("{\"schemaVersion\":\"1.4\",\"characterName\":\"A\"}");
            Assert.IsNotNull(data.speechBubbleAnchor);
            Assert.IsFalse(data.speechBubbleAnchor.enabled);
        }
    }
}

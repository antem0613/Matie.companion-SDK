using System.Collections.Generic;
using System.Linq;
using Antem0613.MatieCompanionSDK.Tests;
using Antem0613.MatieCoreSDK;
using NUnit.Framework;
using UnityEngine;

namespace Antem0613.MatieCompanionSDK.Editor.Tests
{
    /// <summary>
    /// 設定のコンポーネントの書き出し・取り除き（CompanionAuthoring）と、バンドルに残せるスクリプトの判定（CompanionScriptPolicy）。spec/sdk.md §2.6
    /// </summary>
    public class CompanionAuthoringTests
    {
        GameObject _root;
        Transform _head;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("Root", typeof(Animator));
            _head = Child(Child(_root.transform, "Armature"), "Head");
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_root);
        }

        static Transform Child(Transform parent, string name)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }

        static List<string> Codes(List<CharacterPackageIssue> issues) => issues.Select(i => i.code).ToList();

        [Test]
        public void WriteAll_WritersWriteObjectPaths()
        {
            //非アクティブのオブジェクトの設定も書く
            _head.gameObject.SetActive(false);
            _head.gameObject.AddComponent<TestPathWriter>().target = _head;
            var data = new CompanionCharacterData();
            var issues = new List<CharacterPackageIssue>();

            CompanionAuthoring.WriteAll(_root, data, issues);

            Assert.AreEqual("Armature/Head", data.characterName);
            CollectionAssert.IsEmpty(issues);
        }

        [Test]
        public void WriteAll_ReferenceOutsideTheCharacterIsAnError()
        {
            var outside = new GameObject("Outside");
            try
            {
                _root.AddComponent<TestPathWriter>().target = outside.transform;
                var issues = new List<CharacterPackageIssue>();

                CompanionAuthoring.WriteAll(_root, new CompanionCharacterData(), issues);

                CollectionAssert.AreEqual(new[] { CharacterPackageErrorCodes.CharReferenceOutside }, Codes(issues));
                Assert.IsTrue(issues[0].isError);
            }
            finally
            {
                Object.DestroyImmediate(outside);
            }
        }

        [Test]
        public void WriteAll_AmbiguousPathIsAWarning()
        {
            Child(_head.parent, "Head");
            _root.AddComponent<TestPathWriter>().target = _head;
            var issues = new List<CharacterPackageIssue>();

            CompanionAuthoring.WriteAll(_root, new CompanionCharacterData(), issues);

            CollectionAssert.AreEqual(new[] { CharacterPackageErrorCodes.WarnAmbiguousObjectPath }, Codes(issues));
            Assert.IsFalse(issues[0].isError);
        }

        [Test]
        public void RemoveAll_RemovesOnlyAuthoringComponents()
        {
            _root.AddComponent<CompanionDescripter>();
            _root.AddComponent<CompanionAnimationSettings>();
            _head.gameObject.AddComponent<TestPathWriter>();

            Assert.AreEqual(3, CompanionAuthoring.RemoveAll(_root));

            Assert.IsNull(_root.GetComponent<CompanionDescripter>());
            Assert.IsNull(_root.GetComponent<CompanionAnimationSettings>());
            Assert.IsNull(_head.GetComponent<TestPathWriter>());
            Assert.IsNotNull(_root.GetComponent<Animator>());
        }

        [Test]
        public void CollectUnsupported_FindsScriptsTheAppDoesNotHave()
        {
            _head.gameObject.AddComponent<TestForeignBehaviour>();
            //設定のコンポーネントは取り除くので対象にしない
            _root.AddComponent<CompanionDescripter>();
            var issues = new List<CharacterPackageIssue>();

            Assert.AreEqual(1, CompanionScriptPolicy.CollectUnsupported(_root, issues));
            Assert.AreEqual(CharacterPackageErrorCodes.CharUnsupportedScript, issues[0].code);
            StringAssert.Contains("Armature/Head", issues[0].detail);
        }

        [Test]
        public void IsAllowedPackage_UnityAndAlignedPackagesOnly()
        {
            Assert.IsTrue(CompanionScriptPolicy.IsAllowedPackage("com.unity.render-pipelines.universal"));
            Assert.IsTrue(CompanionScriptPolicy.IsAllowedPackage("com.vrmc.vrm"));
            Assert.IsTrue(CompanionScriptPolicy.IsAllowedPackage("com.hecomi.ulipsync"));
            Assert.IsTrue(CompanionScriptPolicy.IsAllowedPackage("com.antem0613.matie-coresdk"));
            //SDK だけのパッケージはアプリにない
            Assert.IsFalse(CompanionScriptPolicy.IsAllowedPackage("com.antem0613.matie-companionsdk"));
            Assert.IsFalse(CompanionScriptPolicy.IsAllowedPackage("jp.lilxyzw.liltoon"));
            Assert.IsFalse(CompanionScriptPolicy.IsAllowedPackage(null));
        }

        // --- 吹き出しの基準点（spec/sdk.md §2.7） ---

        [Test]
        public void SpeechBubbleAnchor_WritesOffsetInRootLocalSpace()
        {
            //ルートの回転・スケールはオフセットに含めない（正面を向いた状態でのオフセット）
            _root.transform.SetPositionAndRotation(new Vector3(3f, 1f, -2f), Quaternion.Euler(0f, 90f, 0f));
            _root.transform.localScale = Vector3.one * 2f;
            _head.localPosition = Vector3.zero;
            var anchor = Child(_head, "Anchor");
            anchor.localPosition = new Vector3(0.1f, 1.5f, 0.2f);
            anchor.gameObject.AddComponent<SpeechBubbleAnchor>();
            var data = new CompanionCharacterData();
            var issues = new List<CharacterPackageIssue>();

            CompanionAuthoring.WriteAll(_root, data, issues);

            Assert.IsTrue(data.speechBubbleAnchor.enabled);
            Assert.That(Vector3.Distance(new Vector3(0.1f, 1.5f, 0.2f), data.speechBubbleAnchor.offset), Is.LessThan(1e-4f));
            CollectionAssert.IsEmpty(issues);
        }

        [Test]
        public void SpeechBubbleAnchor_SecondOneIsAWarningAndIgnored()
        {
            var first = Child(_root.transform, "First");
            first.localPosition = Vector3.up;
            first.gameObject.AddComponent<SpeechBubbleAnchor>();
            var second = Child(_root.transform, "Second");
            second.localPosition = Vector3.up * 2f;
            second.gameObject.AddComponent<SpeechBubbleAnchor>();
            var data = new CompanionCharacterData();
            var issues = new List<CharacterPackageIssue>();

            CompanionAuthoring.WriteAll(_root, data, issues);

            Assert.AreEqual(Vector3.up, data.speechBubbleAnchor.offset);
            CollectionAssert.AreEqual(new[] { CharacterPackageErrorCodes.WarnMultipleSpeechBubbleAnchors }, Codes(issues));
        }

        [Test]
        public void SpeechBubbleAnchor_IsRemovedAtExport()
        {
            Child(_root.transform, "Anchor").gameObject.AddComponent<SpeechBubbleAnchor>();
            Assert.AreEqual(1, CompanionAuthoring.RemoveAll(_root));
            Assert.IsNull(_root.GetComponentInChildren<SpeechBubbleAnchor>(true));
        }

        [Test]
        public void IsAllowed_AuthoringComponentsAreAllowed()
        {
            //エクスポート時に取り除くので、残るスクリプトとしては数えない
            Assert.IsTrue(CompanionScriptPolicy.IsAllowed(typeof(CompanionDescripter)));
            Assert.IsFalse(CompanionScriptPolicy.IsAllowed(typeof(TestForeignBehaviour)));
        }
    }
}

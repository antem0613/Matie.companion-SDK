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

            //左右を決めないもの（Both）は、ルートの正中面で左右対称の組になる。画面の左は +X の側
            var anchorData = data.speechBubbleAnchor;
            Assert.IsTrue(anchorData.enabled);
            Assert.IsTrue(anchorData.hasLeft && anchorData.hasRight);
            Assert.That(Vector3.Distance(new Vector3(0.1f, 1.5f, 0.2f), anchorData.leftOffset), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(new Vector3(-0.1f, 1.5f, 0.2f), anchorData.rightOffset), Is.LessThan(1e-4f));
            CollectionAssert.IsEmpty(issues);
        }

        [Test]
        public void SpeechBubbleAnchor_LeftAndRight_AreWrittenSeparately()
        {
            var left = Child(_root.transform, "Left");
            left.localPosition = new Vector3(0.2f, 1.6f, 0f);
            left.gameObject.AddComponent<SpeechBubbleAnchor>().side = SpeechBubbleAnchor.AnchorSide.Left;
            var right = Child(_root.transform, "Right");
            right.localPosition = new Vector3(-0.3f, 1.4f, 0f);
            right.gameObject.AddComponent<SpeechBubbleAnchor>().side = SpeechBubbleAnchor.AnchorSide.Right;
            var data = new CompanionCharacterData();
            var issues = new List<CharacterPackageIssue>();

            CompanionAuthoring.WriteAll(_root, data, issues);

            var anchorData = data.speechBubbleAnchor;
            Assert.AreEqual(new Vector3(0.2f, 1.6f, 0f), anchorData.leftOffset);
            Assert.AreEqual(new Vector3(-0.3f, 1.4f, 0f), anchorData.rightOffset);
            CollectionAssert.IsEmpty(issues);
        }

        [Test]
        public void SpeechBubbleAnchor_OneSideOnly_LeavesTheOtherSideEmpty()
        {
            var right = Child(_root.transform, "Right");
            right.localPosition = new Vector3(-0.3f, 1.4f, 0f);
            right.gameObject.AddComponent<SpeechBubbleAnchor>().side = SpeechBubbleAnchor.AnchorSide.Right;
            var data = new CompanionCharacterData();

            CompanionAuthoring.WriteAll(_root, data, new List<CharacterPackageIssue>());

            Assert.IsTrue(data.speechBubbleAnchor.HasSide(CompanionBubbleSide.Right));
            Assert.IsFalse(data.speechBubbleAnchor.HasSide(CompanionBubbleSide.Left));
        }

        [Test]
        public void SpeechBubbleAnchor_SecondOneOnTheSameSideIsAWarningAndIgnored()
        {
            var first = Child(_root.transform, "First");
            first.localPosition = Vector3.up;
            first.gameObject.AddComponent<SpeechBubbleAnchor>().side = SpeechBubbleAnchor.AnchorSide.Left;
            var second = Child(_root.transform, "Second");
            second.localPosition = Vector3.up * 2f;
            second.gameObject.AddComponent<SpeechBubbleAnchor>().side = SpeechBubbleAnchor.AnchorSide.Left;
            var data = new CompanionCharacterData();
            var issues = new List<CharacterPackageIssue>();

            CompanionAuthoring.WriteAll(_root, data, issues);

            Assert.AreEqual(Vector3.up, data.speechBubbleAnchor.leftOffset);
            CollectionAssert.AreEqual(new[] { CharacterPackageErrorCodes.WarnMultipleSpeechBubbleAnchors }, Codes(issues));
        }

        [Test]
        public void SpeechBubbleAnchorTools_Split_MakesLeftAndRightMirroredAboutTheRoot()
        {
            //インスペクターの「左と右に分ける」。+X の側の点は左になり、右は左右対称の位置に作る
            _root.transform.SetPositionAndRotation(new Vector3(1f, 0f, 0f), Quaternion.Euler(0f, 30f, 0f));
            var anchor = Child(_root.transform, "Anchor");
            anchor.localPosition = new Vector3(0.2f, 1.5f, 0.1f);
            var both = anchor.gameObject.AddComponent<SpeechBubbleAnchor>();

            SpeechBubbleAnchorTools.Split(_root, both);

            var left = SpeechBubbleAnchorTools.Find(_root, SpeechBubbleAnchor.AnchorSide.Left);
            var right = SpeechBubbleAnchorTools.Find(_root, SpeechBubbleAnchor.AnchorSide.Right);
            Assert.AreSame(both, left);
            Assert.IsNotNull(right);
            var rightLocal = _root.transform.InverseTransformPoint(right.transform.position);
            Assert.That(Vector3.Distance(new Vector3(-0.2f, 1.5f, 0.1f), rightLocal), Is.LessThan(1e-4f));
        }

        [Test]
        public void SpeechBubbleAnchorTools_Setup_CreatesLeftAndRight_AndAddsOnlyTheMissingSide()
        {
            //インスペクターの「セットアップ」。何もなければ左右を作る
            var anchors = SpeechBubbleAnchorTools.Setup(_root);
            Assert.AreEqual(2, SpeechBubbleAnchorTools.FindAll(_root).Length);
            Assert.AreEqual(SpeechBubbleAnchor.AnchorSide.Left, anchors[0].side);
            Assert.AreEqual(SpeechBubbleAnchor.AnchorSide.Right, anchors[1].side);

            //片方を消してからもう一度押すと、足りない側だけを作る（残った側は動かさない）
            var left = anchors[0];
            left.transform.position += Vector3.up;
            var leftPosition = left.transform.position;
            Object.DestroyImmediate(anchors[1].gameObject);

            SpeechBubbleAnchorTools.Setup(_root);

            Assert.AreEqual(2, SpeechBubbleAnchorTools.FindAll(_root).Length);
            Assert.AreSame(left, SpeechBubbleAnchorTools.Find(_root, SpeechBubbleAnchor.AnchorSide.Left));
            Assert.AreEqual(leftPosition, left.transform.position);
            Assert.IsNotNull(SpeechBubbleAnchorTools.Find(_root, SpeechBubbleAnchor.AnchorSide.Right));
        }

        [Test]
        public void SpeechBubbleAnchorTools_InitialPositions_LeftIsOnPlusXSide()
        {
            var left = SpeechBubbleAnchorTools.InitialPosition(_root, SpeechBubbleAnchor.AnchorSide.Left);
            var right = SpeechBubbleAnchorTools.InitialPosition(_root, SpeechBubbleAnchor.AnchorSide.Right);

            Assert.Greater(_root.transform.InverseTransformPoint(left).x, 0f);
            Assert.Less(_root.transform.InverseTransformPoint(right).x, 0f);
        }

        [Test]
        public void SpeechBubbleAnchor_IsRemovedAtExport()
        {
            Child(_root.transform, "Anchor").gameObject.AddComponent<SpeechBubbleAnchor>();
            Assert.AreEqual(1, CompanionAuthoring.RemoveAll(_root));
            Assert.IsNull(_root.GetComponentInChildren<SpeechBubbleAnchor>(true));
        }

        // --- 揺れモノ（spec/sdk.md §2.7） ---

        CompanionSpringBone AddHairSpring(out Transform hair1, out Transform hair2)
        {
            hair1 = Child(_head, "Hair1");
            hair2 = Child(hair1, "Hair2");
            hair2.localPosition = new Vector3(0f, -0.1f, 0f);
            var spring = _root.AddComponent<CompanionSpringBone>();
            spring.springName = "hair";
            spring.windowForce = 0.5f;
            spring.joints.Add(new CompanionSpringBone.Joint { transform = hair1, stiffness = 0.8f, hitRadius = 0.03f });
            spring.joints.Add(new CompanionSpringBone.Joint { transform = hair2 });
            return spring;
        }

        [Test]
        public void SpringBone_WritesJointsAsPaths()
        {
            AddHairSpring(out _, out _);
            var data = new CompanionCharacterData();
            var issues = new List<CharacterPackageIssue>();

            CompanionAuthoring.WriteAll(_root, data, issues);

            CollectionAssert.IsEmpty(issues);
            Assert.AreEqual(1, data.springBone.springs.Count);
            var spring = data.springBone.springs[0];
            Assert.AreEqual("hair", spring.name);
            Assert.AreEqual(0.5f, spring.windowForce);
            CollectionAssert.AreEqual(new[] { "Armature/Head/Hair1", "Armature/Head/Hair1/Hair2" }, spring.joints.Select(j => j.path).ToArray());
            Assert.AreEqual(0.8f, spring.joints[0].stiffness);
            Assert.AreEqual(0.03f, spring.joints[0].hitRadius);
        }

        [Test]
        public void SpringBone_SharedColliderGroupIsWrittenOnce()
        {
            var first = AddHairSpring(out _, out _);
            var second = _root.AddComponent<CompanionSpringBone>();
            var tail1 = Child(_head, "Tail1");
            second.joints.Add(new CompanionSpringBone.Joint { transform = tail1 });
            second.joints.Add(new CompanionSpringBone.Joint { transform = Child(tail1, "Tail2") });

            var collider = _head.gameObject.AddComponent<CompanionSpringBoneCollider>();
            collider.radius = 0.1f;
            var group = _root.AddComponent<CompanionSpringBoneColliderGroup>();
            group.groupName = "head";
            group.colliders.Add(collider);
            first.colliderGroups.Add(group);
            second.colliderGroups.Add(group);
            var data = new CompanionCharacterData();

            CompanionAuthoring.WriteAll(_root, data, new List<CharacterPackageIssue>());

            Assert.AreEqual(1, data.springBone.colliderGroups.Count);
            Assert.AreEqual("Armature/Head", data.springBone.colliderGroups[0].colliders[0].path);
            Assert.AreEqual(0.1f, data.springBone.colliderGroups[0].colliders[0].radius);
            CollectionAssert.AreEqual(new[] { 0 }, data.springBone.springs[0].colliderGroups);
            CollectionAssert.AreEqual(new[] { 0 }, data.springBone.springs[1].colliderGroups);
        }

        [Test]
        public void SpringBone_TooShortIsAWarningAndSkipped()
        {
            var spring = _root.AddComponent<CompanionSpringBone>();
            spring.joints.Add(new CompanionSpringBone.Joint { transform = _head });
            var data = new CompanionCharacterData();
            var issues = new List<CharacterPackageIssue>();

            CompanionAuthoring.WriteAll(_root, data, issues);

            Assert.AreEqual(0, data.springBone.springs.Count);
            CollectionAssert.AreEqual(new[] { CharacterPackageErrorCodes.WarnSpringTooShort }, Codes(issues));
        }

        [Test]
        public void SpringBone_JointsNotParentAndChildAreAWarning()
        {
            var spring = _root.AddComponent<CompanionSpringBone>();
            spring.joints.Add(new CompanionSpringBone.Joint { transform = _head });
            spring.joints.Add(new CompanionSpringBone.Joint { transform = Child(_root.transform, "Other") });
            var data = new CompanionCharacterData();
            var issues = new List<CharacterPackageIssue>();

            CompanionAuthoring.WriteAll(_root, data, issues);

            Assert.AreEqual(1, data.springBone.springs.Count);
            CollectionAssert.AreEqual(new[] { CharacterPackageErrorCodes.WarnSpringJointNotChild }, Codes(issues));
        }

        [Test]
        public void SpringBone_JointOutsideTheCharacterStopsTheExport()
        {
            var outside = new GameObject("Outside");
            try
            {
                var spring = _root.AddComponent<CompanionSpringBone>();
                spring.joints.Add(new CompanionSpringBone.Joint { transform = _head });
                spring.joints.Add(new CompanionSpringBone.Joint { transform = outside.transform });
                var data = new CompanionCharacterData();
                var issues = new List<CharacterPackageIssue>();

                CompanionAuthoring.WriteAll(_root, data, issues);

                Assert.AreEqual(0, data.springBone.springs.Count);
                Assert.IsTrue(issues.Any(i => i.isError && i.code == CharacterPackageErrorCodes.CharReferenceOutside));
            }
            finally
            {
                Object.DestroyImmediate(outside);
            }
        }

        [Test]
        public void SpringBone_ComponentsAreRemovedAtExport()
        {
            var spring = AddHairSpring(out _, out _);
            var collider = _head.gameObject.AddComponent<CompanionSpringBoneCollider>();
            var group = _root.AddComponent<CompanionSpringBoneColliderGroup>();
            group.colliders.Add(collider);
            spring.colliderGroups.Add(group);

            Assert.AreEqual(3, CompanionAuthoring.RemoveAll(_root));
        }

        [Test]
        public void SpringBone_FillJointsFromFollowsFirstChildren()
        {
            AddHairSpring(out var hair1, out var hair2);
            var spring = _root.GetComponent<CompanionSpringBone>();
            var hair3 = Child(hair2, "Hair3");

            spring.FillJointsFrom(hair1);

            CollectionAssert.AreEqual(new[] { hair1, hair2, hair3 }, spring.joints.Select(j => j.transform).ToArray());
            Assert.AreEqual(0.8f, spring.joints[2].stiffness, "最初の関節の値を使う");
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

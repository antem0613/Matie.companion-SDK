using NUnit.Framework;
using UnityEngine;

namespace Antem0613.MatieCoreSDK.Editor.Tests
{
    /// <summary>
    /// キャラクターの中のオブジェクトのパス（spec/sdk.md §2.6）
    /// </summary>
    public class CompanionObjectPathTests
    {
        GameObject _root;
        Transform _head;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("Root");
            var armature = Child(_root.transform, "Armature");
            var hips = Child(armature, "Hips");
            _head = Child(Child(hips, "Spine"), "Head");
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

        [Test]
        public void TryGetPath_IsRelativeToRoot()
        {
            Assert.IsTrue(CompanionObjectPath.TryGetPath(_root.transform, _head, out var path));
            Assert.AreEqual("Armature/Hips/Spine/Head", path);
        }

        [Test]
        public void TryGetPath_RootIsEmpty()
        {
            Assert.IsTrue(CompanionObjectPath.TryGetPath(_root.transform, _root.transform, out var path));
            Assert.AreEqual("", path);
        }

        [Test]
        public void TryGetPath_FalseOutsideRoot()
        {
            var other = new GameObject("Other");
            try
            {
                Assert.IsFalse(CompanionObjectPath.TryGetPath(_root.transform, other.transform, out _));
            }
            finally
            {
                Object.DestroyImmediate(other);
            }
        }

        [Test]
        public void Find_ReturnsTheObjectOfThePath()
        {
            Assert.AreEqual(_head, CompanionObjectPath.Find(_root.transform, "Armature/Hips/Spine/Head"));
            Assert.AreEqual(_root.transform, CompanionObjectPath.Find(_root.transform, ""));
            Assert.IsNull(CompanionObjectPath.Find(_root.transform, "Armature/Hips/Tail"));
        }

        [Test]
        public void IsUnique_FalseWithSameNamedSibling()
        {
            Assert.IsTrue(CompanionObjectPath.IsUnique(_root.transform, _head));

            //Head の親（Spine）と同じ名前の兄弟を Hips の下に作る
            Child(_head.parent.parent, "Spine");
            Assert.IsFalse(CompanionObjectPath.IsUnique(_root.transform, _head));
        }

        [Test]
        public void IsUnique_FalseWithSeparatorInName()
        {
            var slashed = Child(_head, "a/b");
            Assert.IsFalse(CompanionObjectPath.IsUnique(_root.transform, slashed));
        }
    }
}

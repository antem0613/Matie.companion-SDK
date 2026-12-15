using System.Collections.Generic;
using System.Linq;
using Antem0613.MatieCompanionSDK.Emulator;
using Antem0613.MatieCoreSDK;
using NUnit.Framework;
using UnityEngine;

/// <summary>表情とリップシンクの設定（CompanionFace）の書き出し、名前からの割り当て、エミュレーターの母音。spec/sdk.md §2.8</summary>
public class CompanionFaceAuthoringTests
{
    GameObject _root;
    SkinnedMeshRenderer _face;
    SkinnedMeshRenderer _eyes;
    SkinnedMeshRenderer _brows;
    readonly List<Mesh> _meshes = new List<Mesh>();

    [SetUp]
    public void SetUp()
    {
        _root = new GameObject("Root", typeof(Animator));
        _face = Renderer("MTH_DEF", "blendShape1.MTH_A", "blendShape1.MTH_I", "blendShape1.MTH_U", "blendShape1.MTH_E", "blendShape1.MTH_O", "blendShape1.MTH_SMILE1", "blendShape1.MTH_ANGRY1");
        _eyes = Renderer("EYE_DEF", "blendShape2.EYE_SMILE1", "blendShape2.EYE_ANGRY1", "blendShape2.EYE_SAD", "blendShape2.EYE_SURPRISE");
        _brows = Renderer("BLW_DEF", "blendShape3.BLW_ANG1", "blendShape3.BLW_SAP", "blendShape3.BLW_CONF", "blendShape3.BLW_SLANG");
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(_root);
        foreach (var mesh in _meshes) Object.DestroyImmediate(mesh);
        _meshes.Clear();
    }

    SkinnedMeshRenderer Renderer(string name, params string[] shapes)
    {
        var go = new GameObject(name);
        go.transform.SetParent(_root.transform, false);
        var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.right, Vector3.up }, triangles = new[] { 0, 1, 2 } };
        foreach (var shape in shapes) mesh.AddBlendShapeFrame(shape, 100f, new Vector3[3], null, null);
        _meshes.Add(mesh);
        var renderer = go.AddComponent<SkinnedMeshRenderer>();
        renderer.sharedMesh = mesh;
        return renderer;
    }

    [Test]
    public void WriteTo_WritesPathsAndSkipsMissingShapes()
    {
        var face = _root.AddComponent<CompanionFace>();
        face.happy.shapes.Add(new CompanionFace.Shape { renderer = _face, blendShape = "blendShape1.MTH_SMILE1", weight = 80f });
        face.happy.shapes.Add(new CompanionFace.Shape { renderer = _eyes, blendShape = "blendShape2.EYE_SMILE1" });
        face.sad.shapes.Add(new CompanionFace.Shape { renderer = _eyes, blendShape = "Cry" });
        face.a.shapes.Add(new CompanionFace.Shape { renderer = _face, blendShape = "blendShape1.MTH_A" });
        var data = new CompanionCharacterData();
        var issues = new List<CharacterPackageIssue>();

        CompanionAuthoring.WriteAll(_root, data, issues);

        Assert.AreEqual(1, data.face.expressions.Count);
        var happy = data.face.expressions[0];
        Assert.AreEqual("happy", happy.emotion);
        Assert.AreEqual("MTH_DEF", happy.shapes[0].rendererPath);
        Assert.AreEqual(80f, happy.shapes[0].weight);
        Assert.AreEqual("EYE_DEF", happy.shapes[1].rendererPath);
        Assert.AreEqual("A", data.face.lipSync.Single().phoneme);
        CollectionAssert.AreEqual(new[] { CharacterPackageErrorCodes.WarnBlendShapeNotFound }, issues.Select(i => i.code));
    }

    [Test]
    public void WriteTo_SecondFaceIsWarnedAndIgnored()
    {
        _root.AddComponent<CompanionFace>().a.shapes.Add(new CompanionFace.Shape { renderer = _face, blendShape = "blendShape1.MTH_A" });
        _eyes.gameObject.AddComponent<CompanionFace>().i.shapes.Add(new CompanionFace.Shape { renderer = _face, blendShape = "blendShape1.MTH_I" });
        var data = new CompanionCharacterData();
        var issues = new List<CharacterPackageIssue>();

        CompanionAuthoring.WriteAll(_root, data, issues);

        Assert.AreEqual("A", data.face.lipSync.Single().phoneme);
        CollectionAssert.AreEqual(new[] { CharacterPackageErrorCodes.WarnMultipleFaces }, issues.Select(i => i.code));
    }

    [Test]
    public void Setup_AssignsShapesByName_AndKeepsWhatIsAlreadySet()
    {
        var existing = _root.AddComponent<CompanionFace>();
        existing.angry.shapes.Add(new CompanionFace.Shape { renderer = _face, blendShape = "blendShape1.MTH_ANGRY1", weight = 50f });

        var face = CompanionFaceTools.Setup(_root);

        Assert.AreSame(existing, face);
        foreach (var vowel in CompanionLipSyncPhonemes.All)
        {
            var shape = face.GetMouth(vowel).shapes.Single();
            Assert.AreSame(_face, shape.renderer, vowel);
            Assert.AreEqual("blendShape1.MTH_" + vowel, shape.blendShape);
        }

        //表情はメッシュごとに 1 つずつ
        CollectionAssert.AreEquivalent(new[] { "blendShape1.MTH_SMILE1", "blendShape2.EYE_SMILE1" }, face.happy.shapes.Select(s => s.blendShape));
        //略語（Unity-chan の ANG・SAP・CONF）は区切った語と一致するものだけ（SLANG は選ばない）
        CollectionAssert.AreEquivalent(new[] { "blendShape2.EYE_SAD", "blendShape3.BLW_CONF" }, face.sad.shapes.Select(s => s.blendShape));
        CollectionAssert.AreEquivalent(new[] { "blendShape2.EYE_SURPRISE", "blendShape3.BLW_SAP" }, face.surprised.shapes.Select(s => s.blendShape));
        //設定済みのものは変えない
        Assert.AreEqual(50f, face.angry.shapes.Single().weight);
        Assert.AreEqual(0, face.relaxed.shapes.Count);
        Assert.AreEqual(0, face.neutral.shapes.Count);
    }

    [Test]
    public void EmulatorLipSync_VowelsFromKanaAndRomaji()
    {
        Assert.AreEqual("A", EmulatorLipSync.VowelOf('か', null, 0));
        Assert.AreEqual("I", EmulatorLipSync.VowelOf('キ', null, 0));
        Assert.AreEqual("O", EmulatorLipSync.VowelOf('o', null, 0));
        Assert.AreEqual("E", EmulatorLipSync.VowelOf('ー', "E", 0));
        Assert.IsNull(EmulatorLipSync.VowelOf('ん', "A", 0));
        Assert.IsNull(EmulatorLipSync.VowelOf('。', "A", 0));
        Assert.IsNotNull(EmulatorLipSync.VowelOf('今', null, 0));
        Assert.AreEqual("U", EmulatorLipSync.VowelAt("すーぱー", 1));
    }
}

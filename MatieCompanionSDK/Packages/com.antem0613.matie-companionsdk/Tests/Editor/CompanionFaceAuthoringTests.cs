using System.Collections.Generic;
using System.Linq;
using Antem0613.MatieCompanionSDK.Emulator;
using Antem0613.MatieCoreSDK;
using NUnit.Framework;
using UnityEngine;

/// <summary>表情（クリップ）とリップシンクの設定（CompanionFace）の書き出し、口の形の名前からの割り当て、エミュレーターの母音。spec/sdk.md §2.8</summary>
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
    public void WriteTo_WritesEmotionsWithClipsAndMouthPaths_AndSkipsMissingShapes()
    {
        var face = _root.AddComponent<CompanionFace>();
        var smile = new AnimationClip { name = "Smile" };
        var surprise = new AnimationClip { name = "Surprise" };
        face.happy = smile;
        face.surprised = surprise;
        face.a.shapes.Add(new CompanionFace.Shape { renderer = _face, blendShape = "blendShape1.MTH_A", weight = 80f });
        face.i.shapes.Add(new CompanionFace.Shape { renderer = _eyes, blendShape = "Cry" });
        var data = new CompanionCharacterData();
        var issues = new List<CharacterPackageIssue>();

        try
        {
            CompanionAuthoring.WriteAll(_root, data, issues);

            CollectionAssert.AreEqual(new[] { "happy", "surprised" }, data.face.emotions);
            var a = data.face.lipSync.Single();
            Assert.AreEqual("A", a.phoneme);
            Assert.AreEqual("MTH_DEF", a.shapes[0].rendererPath);
            Assert.AreEqual(80f, a.shapes[0].weight);
            CollectionAssert.AreEqual(new[] { CharacterPackageErrorCodes.WarnBlendShapeNotFound }, issues.Select(i => i.code));

            //コントローラーに入れるクリップ
            var clips = face.ExpressionClips();
            Assert.AreSame(smile, clips["happy"]);
            Assert.AreSame(surprise, clips["surprised"]);
            Assert.AreEqual(2, clips.Count);
        }
        finally
        {
            Object.DestroyImmediate(smile);
            Object.DestroyImmediate(surprise);
        }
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
    public void Setup_AssignsMouthShapesByName_AndKeepsWhatIsAlreadySet()
    {
        var existing = _root.AddComponent<CompanionFace>();
        existing.o.shapes.Add(new CompanionFace.Shape { renderer = _face, blendShape = "blendShape1.MTH_A", weight = 50f });

        var face = CompanionFaceTools.Setup(_root);

        Assert.AreSame(existing, face);
        foreach (var vowel in new[] { "A", "I", "U", "E" })
        {
            var shape = face.GetMouth(vowel).shapes.Single();
            Assert.AreSame(_face, shape.renderer, vowel);
            Assert.AreEqual("blendShape1.MTH_" + vowel, shape.blendShape);
        }
        //設定済みのものは変えない
        Assert.AreEqual("blendShape1.MTH_A", face.o.shapes.Single().blendShape);
        Assert.AreEqual(50f, face.o.shapes.Single().weight);
        //表情（クリップ）は割り当てない
        foreach (var emotion in CompanionEmotions.All) Assert.IsNull(face.GetExpression(emotion), emotion);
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

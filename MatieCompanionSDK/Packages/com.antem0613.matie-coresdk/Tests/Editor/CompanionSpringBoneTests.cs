using System.Collections.Generic;
using Antem0613.MatieCoreSDK;
using NUnit.Framework;
using UnityEngine;

/// <summary>揺れモノの計算（CompanionSpringBoneSystem）とデータのテスト</summary>
public class CompanionSpringBoneTests
{
    const float Dt = 1f / 60f;

    GameObject _root;
    Transform _a;
    Transform _b;
    Transform _c;

    [SetUp]
    public void SetUp()
    {
        //ルート → A（高さ 1）→ B（+Z に 0.5）→ C（+Z に 0.5）。正面向きに水平に伸びる揺れモノ
        _root = new GameObject("Root");
        _a = CreateChild(_root.transform, "A", new Vector3(0f, 1f, 0f));
        _b = CreateChild(_a, "B", new Vector3(0f, 0f, 0.5f));
        _c = CreateChild(_b, "C", new Vector3(0f, 0f, 0.5f));
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(_root);
    }

    static Transform CreateChild(Transform parent, string name, Vector3 localPosition)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        return go.transform;
    }

    static CompanionSpringBoneData Chain(float stiffness, float gravity, float drag = 0.4f, params string[] paths)
    {
        var spring = new CompanionSpringData { name = "hair" };
        foreach (var path in paths)
        {
            spring.joints.Add(new CompanionSpringJointData
            {
                path = path,
                stiffness = stiffness,
                gravityPower = gravity,
                gravityDir = Vector3.down,
                dragForce = drag,
                hitRadius = 0.02f,
            });
        }
        var data = new CompanionSpringBoneData();
        data.springs.Add(spring);
        return data;
    }

    static CompanionSpringBoneData DefaultChain(float stiffness, float gravity, float drag = 0.4f)
    {
        return Chain(stiffness, gravity, drag, "A/B", "A/B/C");
    }

    static void Run(CompanionSpringBoneSystem system, int frames, Vector3 windowShift = default)
    {
        for (int i = 0; i < frames; i++) system.Step(Dt, windowShift);
    }

    [Test]
    public void Build_SkipsMissingPathsAndReportsThem()
    {
        var warnings = new List<string>();
        var data = Chain(1f, 0f, 0.4f, "A", "A/B", "A/Missing", "A/B/C");

        var system = CompanionSpringBoneSystem.Build(_root.transform, data, warnings);

        Assert.AreEqual(2, system.JointCount, "A と B が揺れる（C は先端）");
        Assert.AreEqual(1, warnings.Count);
        StringAssert.Contains("A/Missing", warnings[0]);
    }

    [Test]
    public void Build_ReportsMissingColliderGroup()
    {
        var warnings = new List<string>();
        var data = DefaultChain(1f, 0f);
        data.springs[0].colliderGroups.Add(3);

        CompanionSpringBoneSystem.Build(_root.transform, data, warnings);

        Assert.AreEqual(1, warnings.Count);
    }

    [Test]
    public void Gravity_PullsTheTailDown()
    {
        var system = CompanionSpringBoneSystem.Build(_root.transform, DefaultChain(0f, 1f));

        Run(system, 120);

        Assert.Less(_c.position.y, _b.position.y - 0.4f, "重力で先端が下がる");
        Assert.AreEqual(0.5f, Vector3.Distance(_b.position, _c.position), 1e-4f, "長さは変わらない");
    }

    [Test]
    public void Stiffness_KeepsTheRestPoseWithoutForces()
    {
        var system = CompanionSpringBoneSystem.Build(_root.transform, DefaultChain(1f, 0f));

        Run(system, 60);

        Assert.AreEqual(1f, _c.position.y, 1e-4f);
        Assert.AreEqual(1f, _c.position.z, 1e-4f);
    }

    [Test]
    public void WindowShift_MakesTheTailLagBehind()
    {
        var system = CompanionSpringBoneSystem.Build(_root.transform, DefaultChain(1f, 0f));

        //キャラクターが +X へ動いたのと同じ（ウィンドウだけ動く）
        Run(system, 10, new Vector3(0.05f, 0f, 0f));

        Assert.Less(_c.position.x, -0.01f, "先端は動いた向きと逆に遅れる");
    }

    [Test]
    public void WindowForceZero_IgnoresWindowShift()
    {
        var data = DefaultChain(1f, 0f);
        data.springs[0].windowForce = 0f;
        var system = CompanionSpringBoneSystem.Build(_root.transform, data);

        Run(system, 10, new Vector3(0.05f, 0f, 0f));

        Assert.AreEqual(0f, _c.position.x, 1e-4f);
    }

    [Test]
    public void RootRotation_DoesNotSwingTheSpring()
    {
        var system = CompanionSpringBoneSystem.Build(_root.transform, DefaultChain(1f, 0f, drag: 0f));
        Run(system, 5);

        _root.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
        Run(system, 1);

        //+Z に伸びていた揺れモノが、回転のあとすぐ +X を向く（揺れていない）
        var direction = (_c.position - _b.position).normalized;
        Assert.AreEqual(1f, direction.x, 1e-3f);
    }

    [Test]
    public void RootScale_KeepsTheShape()
    {
        var system = CompanionSpringBoneSystem.Build(_root.transform, DefaultChain(1f, 0f));
        Run(system, 5);

        _root.transform.localScale = Vector3.one * 2f;
        Run(system, 5);

        Assert.AreEqual(1f, Vector3.Distance(_b.position, _c.position), 1e-3f, "長さは拡大率の分だけ伸びる");
        Assert.AreEqual(2f, _c.position.y, 1e-3f, "向きは変わらない");
    }

    [Test]
    public void SphereCollider_PushesTheTailOut()
    {
        var data = DefaultChain(0f, 1f);
        var group = new CompanionSpringBoneColliderGroupData { name = "body" };
        //B の真下（先端が落ちてくる位置）に球を置く。揺れない親の A に付ける
        group.colliders.Add(new CompanionSpringBoneColliderData
        {
            path = "A",
            shape = CompanionSpringBoneColliderShape.Sphere,
            offset = new Vector3(0f, -0.5f, 0.5f),
            radius = 0.2f,
        });
        data.colliderGroups.Add(group);
        data.springs[0].colliderGroups.Add(0);
        var system = CompanionSpringBoneSystem.Build(_root.transform, data);

        Run(system, 120);

        var center = _b.position + new Vector3(0f, -0.5f, 0f);
        Assert.Greater(Vector3.Distance(_c.position, center), 0.2f, "先端は球の中に入らない（長さを保つので当たりの半径より少し入りうる）");
    }

    [Test]
    public void RestorePose_PutsJointsBack()
    {
        var system = CompanionSpringBoneSystem.Build(_root.transform, DefaultChain(0f, 1f));
        Run(system, 60);

        system.RestorePose();

        Assert.AreEqual(Quaternion.identity, _b.localRotation);
    }

    [Test]
    public void Data_RoundTripsThroughJson()
    {
        var data = new CompanionCharacterData();
        data.springBone = DefaultChain(0.5f, 0.2f);
        data.springBone.springs[0].windowForce = 0.3f;

        var restored = JsonUtility.FromJson<CompanionCharacterData>(JsonUtility.ToJson(data));

        Assert.AreEqual(1, restored.springBone.springs.Count);
        Assert.AreEqual(0.3f, restored.springBone.springs[0].windowForce);
        Assert.AreEqual("A/B/C", restored.springBone.springs[0].joints[1].path);
    }

    [Test]
    public void OldData_HasNoSprings()
    {
        var restored = JsonUtility.FromJson<CompanionCharacterData>("{\"schemaVersion\":\"1.4\"}");

        Assert.IsNotNull(restored.springBone);
        Assert.AreEqual(0, restored.springBone.springs.Count);
    }
}

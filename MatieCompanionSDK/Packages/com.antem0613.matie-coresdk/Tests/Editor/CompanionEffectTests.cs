using System.Collections.Generic;
using System.Linq;
using Antem0613.MatieCoreSDK;
using NUnit.Framework;
using UnityEngine;

/// <summary>エフェクト（CompanionEffectState・CompanionEffectPlayer・CompanionEffectHitTest）のテスト</summary>
public class CompanionEffectTests
{
    GameObject _root;
    GameObject _effect;

    [SetUp]
    public void SetUp()
    {
        _root = new GameObject("Root");
        _effect = new GameObject("Sparkle");
        _effect.transform.SetParent(_root.transform, false);
        _effect.SetActive(false);
    }

    [TearDown]
    public void TearDown()
    {
        if (_effect != null) CompanionEffectPlayer.ForceStop(_effect, true);
        Object.DestroyImmediate(_root);
    }

    [Test]
    public void Acquire_ActivatesAndStartsTrails()
    {
        var trail = _effect.AddComponent<TrailRenderer>();
        trail.emitting = false;

        CompanionEffectPlayer.Acquire(_effect);

        Assert.IsTrue(_effect.activeSelf);
        Assert.IsTrue(trail.emitting);
    }

    [Test]
    public void Release_StopsOnlyWhenEveryRequestIsReleased()
    {
        var trail = _effect.AddComponent<TrailRenderer>();

        //状態 A に入る → 状態 B に入る（同じエフェクト）→ A を出る
        CompanionEffectPlayer.Acquire(_effect);
        CompanionEffectPlayer.Acquire(_effect);
        CompanionEffectPlayer.Release(_effect, clear: false);

        Assert.IsTrue(trail.emitting, "B がまだ再生している");
        Assert.AreEqual(1, CompanionEffectPlayer.GetRequestCount(_effect));

        CompanionEffectPlayer.Release(_effect, clear: false);

        Assert.IsFalse(trail.emitting);
        Assert.AreEqual(0, CompanionEffectPlayer.GetRequestCount(_effect));
    }

    [Test]
    public void ForceStop_IgnoresRequests()
    {
        var trail = _effect.AddComponent<TrailRenderer>();
        CompanionEffectPlayer.Acquire(_effect);
        CompanionEffectPlayer.Acquire(_effect);

        CompanionEffectPlayer.ForceStop(_effect, clear: true);

        Assert.IsFalse(trail.emitting);
        Assert.AreEqual(0, CompanionEffectPlayer.GetRequestCount(_effect));
    }

    [Test]
    public void PlaysOnAwake_OnlyWhenActiveWithPlayOnAwakeParticles()
    {
        var particle = _effect.AddComponent<ParticleSystem>();
        var main = particle.main;
        main.playOnAwake = true;

        Assert.IsFalse(CompanionEffectPlayer.PlaysOnAwake(_effect), "非アクティブなら再生されない");

        _effect.SetActive(true);
        Assert.IsTrue(CompanionEffectPlayer.PlaysOnAwake(_effect));

        main.playOnAwake = false;
        Assert.IsFalse(CompanionEffectPlayer.PlaysOnAwake(_effect));
    }

    [Test]
    public void CollectIssues_ReportsMissingAndPlayOnAwakeEffects()
    {
        _effect.SetActive(true);
        _effect.AddComponent<ParticleSystem>();
        var state = ScriptableObject.CreateInstance<CompanionEffectState>();
        try
        {
            state.effects.Add(new CompanionEffectEntry { path = "Sparkle" });
            state.effects.Add(new CompanionEffectEntry { path = "Missing" });
            var issues = new List<CharacterPackageIssue>();

            CompanionEffectState.CollectIssues(new[] { state }, _root.transform, issues);

            CollectionAssert.AreEquivalent(
                new[] { CharacterPackageErrorCodes.WarnEffectPlaysOnAwake, CharacterPackageErrorCodes.WarnEffectNotFound },
                issues.Select(i => i.code));
            Assert.IsTrue(issues.All(i => !i.isError));
        }
        finally
        {
            Object.DestroyImmediate(state);
        }
    }

    [Test]
    public void PixelProjection_MovesThePixelCenterToTheMiddle()
    {
        var projection = Matrix4x4.Ortho(-2f, 2f, -1.5f, 1.5f, 0.1f, 100f);
        const int width = 400, height = 300, x = 120, y = 210;

        var pixelProjection = CompanionEffectHitTest.PixelProjection(projection, x, y, width, height);

        //画素 (x, y) の中心に写る点
        float ndcX = (x + 0.5f) / width * 2f - 1f;
        float ndcY = (y + 0.5f) / height * 2f - 1f;
        var point = new Vector4(ndcX * 2f, ndcY * 1.5f, -5f, 1f);
        var clip = pixelProjection * point;

        Assert.AreEqual(0f, clip.x / clip.w, 1e-4f);
        Assert.AreEqual(0f, clip.y / clip.w, 1e-4f);

        //隣の画素の中心は、クリップ空間で 2（描画先の端から端）だけずれる
        var neighbor = new Vector4((ndcX + 2f / width) * 2f, ndcY * 1.5f, -5f, 1f);
        var neighborClip = pixelProjection * neighbor;
        Assert.AreEqual(2f, neighborClip.x / neighborClip.w, 1e-3f);
    }

    [Test]
    public void HitTest_RendersThePixelWithoutEffects()
    {
        //左に体（不透明）、右にエフェクトの板を置き、正投影のカメラで見る
        var cameraObject = new GameObject("HitTestSourceCamera");
        var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var effect = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var target = new RenderTexture(64, 32, 24, RenderTextureFormat.ARGB32);
        var hitTest = new CompanionEffectHitTest();
        try
        {
            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 1f;
            camera.aspect = 2f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            camera.targetTexture = target;
            camera.enabled = false;
            cameraObject.transform.position = new Vector3(0f, 0f, -10f);
            body.transform.position = new Vector3(-1f, 0f, 0f);
            effect.transform.position = new Vector3(1f, 0f, 0f);
            hitTest.AddRenderers(new[] { effect.GetComponent<Renderer>() });

            Assert.IsTrue(hitTest.TryReadAlphaWithoutEffects(camera, 16, 16, 64, 32, out float bodyAlpha));
            Assert.IsTrue(hitTest.TryReadAlphaWithoutEffects(camera, 48, 16, 64, 32, out float effectAlpha));
            Assert.IsTrue(hitTest.TryReadAlphaWithoutEffects(camera, 32, 2, 64, 32, out float emptyAlpha));

            Assert.Greater(bodyAlpha, 0.5f, "体の画素は不透明");
            Assert.Less(effectAlpha, 0.1f, "エフェクトの画素は、エフェクトを消すと透明");
            Assert.Less(emptyAlpha, 0.1f, "何もない画素は透明");
            Assert.IsFalse(effect.GetComponent<Renderer>().forceRenderingOff, "描き直したあとエフェクトを戻す");
        }
        finally
        {
            hitTest.Dispose();
            Object.DestroyImmediate(cameraObject);
            Object.DestroyImmediate(body);
            Object.DestroyImmediate(effect);
            target.Release();
            Object.DestroyImmediate(target);
        }
    }
}

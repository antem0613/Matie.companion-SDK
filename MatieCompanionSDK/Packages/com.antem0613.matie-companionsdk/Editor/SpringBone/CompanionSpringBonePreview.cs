using System.Collections.Generic;
using Antem0613.MatieCoreSDK;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 再生しなくても揺れモノを確かめられるプレビュー（DesktopAgent の spec/sdk.md §2.7）。
/// エクスポートと同じく設定のコンポーネントから companion_data を作り、アプリと同じ <see cref="CompanionSpringBoneSystem"/> で動かす。
/// シーンビューでキャラクターのルートを動かすと揺れる。止めると関節の向きを元に戻す（保存・再生・スクリプトの再読み込みの前にも戻す）
/// </summary>
[InitializeOnLoad]
public static class CompanionSpringBonePreview
{
    static CompanionSpringBoneSystem _system;
    static GameObject _root;
    static double _lastTime;
    static Vector3 _nudgeVelocity;
    static double _nudgeUntil;

    /// <summary>プレビュー中のキャラクターのルート。止まっていれば null</summary>
    public static GameObject Root => _system != null ? _root : null;

    static CompanionSpringBonePreview()
    {
        AssemblyReloadEvents.beforeAssemblyReload += Stop;
        EditorSceneManager.sceneSaving += (_, _) => Stop();
        EditorApplication.playModeStateChanged += _ => Stop();
        PrefabStage.prefabSaving += _ => Stop();
    }

    /// <summary>キャラクターのルート（CompanionDescripter のあるオブジェクト。なければヒエラルキーの一番上）</summary>
    public static GameObject FindCharacterRoot(Transform transform)
    {
        var descriptor = transform.GetComponentInParent<CompanionDescripter>(true);
        return descriptor != null ? descriptor.gameObject : transform.root.gameObject;
    }

    /// <summary>プレビューを始める。issues には設定の問題を足す（null なら捨てる）</summary>
    public static void Start(GameObject root, List<CharacterPackageIssue> issues = null)
    {
        Stop();
        if (root == null) return;

        var data = new CompanionCharacterData();
        CompanionAuthoring.WriteAll(root, data, issues ?? new List<CharacterPackageIssue>());

        var warnings = new List<string>();
        _system = CompanionSpringBoneSystem.Build(root.transform, data.springBone, warnings);
        foreach (var warning in warnings) Debug.LogWarning($"[SpringBonePreview] {warning}");

        _root = root;
        _lastTime = EditorApplication.timeSinceStartup;
        EditorApplication.update += Tick;
    }

    public static void Stop()
    {
        if (_system == null) return;

        EditorApplication.update -= Tick;
        if (_root != null) _system.RestorePose();
        _system = null;
        _root = null;
        _nudgeUntil = 0;
        SceneView.RepaintAll();
    }

    /// <summary>
    /// ウィンドウが動いたときの揺れを試す。キャラクターが velocity（ワールドの長さ / 秒）で duration 秒動いたのと同じ揺れを足す
    /// </summary>
    public static void Nudge(Vector3 velocity, float duration)
    {
        _nudgeVelocity = velocity;
        _nudgeUntil = EditorApplication.timeSinceStartup + duration;
    }

    static void Tick()
    {
        if (_root == null || _system == null)
        {
            Stop();
            return;
        }

        double now = EditorApplication.timeSinceStartup;
        float dt = (float)(now - _lastTime);
        _lastTime = now;

        var shift = now < _nudgeUntil ? _nudgeVelocity * dt : Vector3.zero;
        _system.Step(dt, shift);
        SceneView.RepaintAll();
    }
}

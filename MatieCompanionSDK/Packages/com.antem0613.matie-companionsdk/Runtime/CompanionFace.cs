using System;
using System.Collections.Generic;
using Antem0613.MatieCoreSDK;
using UnityEngine;

/// <summary>
/// 表情とリップシンク（DesktopAgent の spec/sdk.md §2.8）。キャラクターのルートに付ける。
/// 感情（neutral・happy・angry・sad・relaxed・surprised）ごとの表情と、母音（A・I・U・E・O）ごとの口の形を、シェイプキーの組で決める。
/// アプリはエージェントの応答の感情の強さで表情を混ぜ、話している声の母音と大きさで口の形を混ぜる。
/// エクスポート時に companion_data の face に書き、このコンポーネントは取り除く
/// </summary>
[AddComponentMenu("Matie.companion/Companion Face")]
[DisallowMultipleComponent]
public class CompanionFace : MonoBehaviour, ICompanionDataWriter
{
    /// <summary>シェイプキー 1 つ</summary>
    [Serializable]
    public class Shape
    {
        public SkinnedMeshRenderer renderer;
        public string blendShape = "";
        [Range(0f, 100f)] public float weight = 100f;
    }

    /// <summary>1 つの表情・口の形（シェイプキーの組）</summary>
    [Serializable]
    public class ShapeSet
    {
        public List<Shape> shapes = new List<Shape>();
    }

    [Header("表情（感情の強さ 1 のときのシェイプキー）")]
    public ShapeSet neutral = new ShapeSet();
    public ShapeSet happy = new ShapeSet();
    public ShapeSet angry = new ShapeSet();
    public ShapeSet sad = new ShapeSet();
    public ShapeSet relaxed = new ShapeSet();
    public ShapeSet surprised = new ShapeSet();

    [Header("リップシンク（声が最大のときの口の形）")]
    public ShapeSet a = new ShapeSet();
    public ShapeSet i = new ShapeSet();
    public ShapeSet u = new ShapeSet();
    public ShapeSet e = new ShapeSet();
    public ShapeSet o = new ShapeSet();

    /// <summary>感情の名前（<see cref="CompanionEmotions"/>）の表情</summary>
    public ShapeSet GetExpression(string emotion)
    {
        switch (CompanionEmotions.Normalize(emotion))
        {
            case CompanionEmotions.Neutral: return neutral;
            case CompanionEmotions.Happy: return happy;
            case CompanionEmotions.Angry: return angry;
            case CompanionEmotions.Sad: return sad;
            case CompanionEmotions.Relaxed: return relaxed;
            case CompanionEmotions.Surprised: return surprised;
            default: return null;
        }
    }

    /// <summary>母音（<see cref="CompanionLipSyncPhonemes"/>）の口の形</summary>
    public ShapeSet GetMouth(string phoneme)
    {
        switch (phoneme)
        {
            case CompanionLipSyncPhonemes.A: return a;
            case CompanionLipSyncPhonemes.I: return i;
            case CompanionLipSyncPhonemes.U: return u;
            case CompanionLipSyncPhonemes.E: return e;
            case CompanionLipSyncPhonemes.O: return o;
            default: return null;
        }
    }

    public void WriteTo(CompanionDataWriteContext context)
    {
        var face = context.Data.face ?? (context.Data.face = new CompanionFaceData());
        if (face.HasExpressions || face.HasLipSync)
        {
            context.Issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.WarnMultipleFaces, name, isError: false));
            return;
        }

        face.expressions = new List<CompanionFaceExpression>();
        foreach (var emotion in CompanionEmotions.All)
        {
            var shapes = Convert(context, GetExpression(emotion), emotion);
            if (shapes.Count > 0) face.expressions.Add(new CompanionFaceExpression { emotion = emotion, shapes = shapes });
        }

        face.lipSync = new List<CompanionLipSyncShape>();
        foreach (var phoneme in CompanionLipSyncPhonemes.All)
        {
            var shapes = Convert(context, GetMouth(phoneme), phoneme);
            if (shapes.Count > 0) face.lipSync.Add(new CompanionLipSyncShape { phoneme = phoneme, shapes = shapes });
        }
    }

    List<CompanionBlendShapeWeight> Convert(CompanionDataWriteContext context, ShapeSet set, string label)
    {
        var result = new List<CompanionBlendShapeWeight>();
        if (set?.shapes == null) return result;

        foreach (var shape in set.shapes)
        {
            if (shape == null || (shape.renderer == null && string.IsNullOrEmpty(shape.blendShape))) continue;

            var mesh = shape.renderer != null ? shape.renderer.sharedMesh : null;
            if (mesh == null || mesh.GetBlendShapeIndex(shape.blendShape ?? string.Empty) < 0)
            {
                string rendererName = shape.renderer != null ? shape.renderer.name : "(none)";
                context.Issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.WarnBlendShapeNotFound,
                    $"{label}: {rendererName} / {shape.blendShape}", isError: false));
                continue;
            }

            if (!context.TryGetPath(shape.renderer.transform, $"CompanionFace ({label})", out string path)) continue;

            result.Add(new CompanionBlendShapeWeight { rendererPath = path, blendShape = shape.blendShape, weight = Mathf.Clamp(shape.weight, 0f, 100f) });
        }
        return result;
    }
}

using System;
using System.Collections.Generic;
using Antem0613.MatieCoreSDK;
using UnityEngine;

/// <summary>
/// 表情とリップシンク（DesktopAgent の spec/sdk.md §2.8）。キャラクターのルートに付ける。
/// 感情（neutral・happy・angry・sad・relaxed・surprised）ごとの表情をアニメーションクリップで、母音（A・I・U・E・O）ごとの口の形をシェイプキーの組で決める。
/// アプリは表情のクリップをループ再生し、エージェントの応答の感情の強さで混ぜる（コントローラーの表情のレイヤー）。口は話している声の母音と大きさで混ぜる。
/// エクスポート時に、表情のクリップはコントローラーに、口の形は companion_data の face に入れ、このコンポーネントは取り除く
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

    /// <summary>1 つの口の形（シェイプキーの組）</summary>
    [Serializable]
    public class ShapeSet
    {
        public List<Shape> shapes = new List<Shape>();
    }

    [Header("表情（感情ごとのアニメーションクリップ。ループ再生し、感情の強さで混ぜる）")]
    [Tooltip("neutral（無表情）のクリップ。なければ、下のレイヤー（まばたきなど）のまま")]
    public AnimationClip neutral;
    public AnimationClip happy;
    public AnimationClip angry;
    public AnimationClip sad;
    public AnimationClip relaxed;
    public AnimationClip surprised;

    [Header("リップシンク（声が最大のときの口の形）")]
    public ShapeSet a = new ShapeSet();
    public ShapeSet i = new ShapeSet();
    public ShapeSet u = new ShapeSet();
    public ShapeSet e = new ShapeSet();
    public ShapeSet o = new ShapeSet();

    /// <summary>感情の名前（<see cref="CompanionEmotions"/>）の表情のクリップ</summary>
    public AnimationClip GetExpression(string emotion)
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

        //表情のクリップはコントローラーに入れる（ExpressionClips。エクスポーターとエミュレーターがマージのときに渡す）。ここではどの感情にあるかだけ記録する
        face.emotions = new List<string>();
        foreach (var emotion in CompanionEmotions.All)
        {
            if (GetExpression(emotion) != null) face.emotions.Add(emotion);
        }

        face.lipSync = new List<CompanionLipSyncShape>();
        foreach (var phoneme in CompanionLipSyncPhonemes.All)
        {
            var shapes = Convert(context, GetMouth(phoneme), phoneme);
            if (shapes.Count > 0) face.lipSync.Add(new CompanionLipSyncShape { phoneme = phoneme, shapes = shapes });
        }
    }

    /// <summary>感情の名前 → 表情のクリップ（クリップのある感情だけ）。コントローラーのマージに渡す</summary>
    public Dictionary<string, AnimationClip> ExpressionClips()
    {
        var clips = new Dictionary<string, AnimationClip>();
        foreach (var emotion in CompanionEmotions.All)
        {
            var clip = GetExpression(emotion);
            if (clip != null) clips[emotion] = clip;
        }
        return clips;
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

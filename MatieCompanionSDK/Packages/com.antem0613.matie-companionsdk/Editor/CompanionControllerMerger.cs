using System.Collections.Generic;
using Antem0613.MatieCoreSDK;
using Antem0613.MatieCoreSDK.Editor;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// エクスポート時に、キャラクターのアニメーションの設定（CompanionAnimationSettings）を既定のコントローラーにマージする（spec/sdk.md §2.5）。
/// 組み立ては MatieCoreSDK の CompanionControllerBuilder（DesktopAgent の既定のコントローラーと共通）
/// </summary>
public static class CompanionControllerMerger
{
    static readonly CompanionAnimatorState[] Slots =
    {
        CompanionAnimatorState.Idle, CompanionAnimatorState.Walk, CompanionAnimatorState.Sit, CompanionAnimatorState.WindowSit,
        CompanionAnimatorState.Grabbed, CompanionAnimatorState.Falling, CompanionAnimatorState.Landing,
    };

    /// <summary>
    /// outputPath にマージしたコントローラーを作る。settings が null ならすべて既定の中身。
    /// emotionClips（感情の名前 → 表情のクリップ。<see cref="CompanionFace.ExpressionClips"/>）があれば、いちばん上に表情のレイヤーを足す（spec/sdk.md §2.8）。
    /// Generic のキャラクター（isHumanoid が false）では、既定の中身にクリップを入れない（Humanoid 用のクリップは動かないため）。
    /// 見つかった問題は result.Issues に入る（エラーがあればエクスポートしない）
    /// </summary>
    public static CompanionControllerBuilder.Result Build(CompanionAnimationSettings settings, bool isHumanoid, string outputPath,
        IDictionary<string, AnimationClip> emotionClips = null)
    {
        var builderSettings = new CompanionControllerBuilder.Settings
        {
            FindClip = isHumanoid ? (System.Func<string, AnimationClip>)FindClip : _ => null,
        };
        if (emotionClips != null)
        {
            foreach (var pair in emotionClips) builderSettings.EmotionClips[pair.Key] = pair.Value;
        }

        var issues = new List<CharacterPackageIssue>();
        var noMotionSlots = new List<string>();
        foreach (var slot in Slots)
        {
            var content = settings != null ? settings.Get(slot) : null;
            if (content == null || !content.IsSet)
            {
                if (!isHumanoid) noMotionSlots.Add(slot.ToString());
                continue;
            }

            if (content.controller is AnimatorController controller)
            {
                builderSettings.Contents[slot] = CompanionStateContent.FromController(controller);
            } else
            {
                issues.Add(OverrideControllerIssue(slot.ToString(), content.controller));
            }
        }

        //Generic では既定の動きを使えないので、指定しなかった状態は動きがない
        if (noMotionSlots.Count > 0)
        {
            issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.WarnGenericStateNoMotion,
                "These states have no motion: " + string.Join(", ", noMotionSlots), isError: false));
        }

        if (settings != null)
        {
            AddLayer(builderSettings, CompanionLayerSlot.Gesture, settings.gesture, issues);
            AddLayer(builderSettings, CompanionLayerSlot.Expression, settings.expression, issues);
        }

        var result = CompanionControllerBuilder.Build(outputPath, builderSettings);
        if (isHumanoid && result.MissingClips.Count > 0)
        {
            issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.WarnDefaultClipMissing,
                "Default clips not found (the states have no motion): " + string.Join(", ", result.MissingClips), isError: false));
        }
        result.Issues.InsertRange(0, issues);
        return result;
    }

    static CharacterPackageIssue OverrideControllerIssue(string slot, RuntimeAnimatorController controller)
    {
        return new CharacterPackageIssue(CharacterPackageErrorCodes.AnimOverrideController,
            $"[{slot}] '{controller.name}' is not an AnimatorController. An override controller is not supported.");
    }

    static void AddLayer(CompanionControllerBuilder.Settings builderSettings, CompanionLayerSlot slot, CompanionAnimationSettings.LayerContent content,
        List<CharacterPackageIssue> issues)
    {
        if (content == null || !content.IsSet) return;

        if (content.controller is AnimatorController controller)
        {
            builderSettings.Layers[slot] = CompanionLayerContent.FromController(controller);
        } else
        {
            issues.Add(OverrideControllerIssue(slot.ToString(), content.controller));
        }
    }

    /// <summary>
    /// 既定の中身のクリップを探す。MatieCoreSDK に同梱する既定の動き（CompanionDefaultMotions.ClipFolder）を使い、
    /// そこになければ、プロジェクトの中から同じ名前のクリップを探す
    /// </summary>
    static AnimationClip FindClip(string clipName)
    {
        if (string.IsNullOrEmpty(clipName)) return null;

        var bundled = CompanionDefaultMotions.FindClip(clipName);
        if (bundled != null) return bundled;

        foreach (var guid in AssetDatabase.FindAssets($"{clipName} t:AnimationClip"))
        {
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(guid)))
            {
                if (asset is AnimationClip clip && clip.name == clipName) return clip;
            }
        }

        return null;
    }
}

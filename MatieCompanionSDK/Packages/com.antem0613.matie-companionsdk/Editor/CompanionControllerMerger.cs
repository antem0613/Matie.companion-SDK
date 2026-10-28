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
    /// Generic のキャラクター（isHumanoid が false）では、既定の中身にクリップを入れない（Humanoid 用のクリップは動かないため）
    /// </summary>
    public static CompanionControllerBuilder.Result Build(CompanionAnimationSettings settings, bool isHumanoid, string outputPath)
    {
        var builderSettings = new CompanionControllerBuilder.Settings
        {
            FindClip = isHumanoid ? (System.Func<string, AnimationClip>)FindClip : _ => null,
        };

        var warnings = new List<string>();
        if (settings != null)
        {
            foreach (var slot in Slots)
            {
                var content = settings.Get(slot);
                if (content == null || !content.IsSet) continue;

                if (content.controller is AnimatorController controller)
                {
                    builderSettings.Contents[slot] = CompanionStateContent.FromController(controller);
                } else
                {
                    warnings.Add($"[{slot}] '{content.controller.name}' is not an AnimatorController (an override controller is not supported). The default content is used.");
                }
            }

            AddLayer(builderSettings, CompanionLayerSlot.Gesture, settings.gesture, settings.gesture.avatarMask, warnings);
            AddLayer(builderSettings, CompanionLayerSlot.Expression, settings.expression, null, warnings);
        }

        var result = CompanionControllerBuilder.Build(outputPath, builderSettings);
        result.Warnings.InsertRange(0, warnings);
        return result;
    }

    static void AddLayer(CompanionControllerBuilder.Settings builderSettings, CompanionLayerSlot slot, CompanionAnimationSettings.LayerContent content,
        AvatarMask mask, List<string> warnings)
    {
        if (content == null || !content.IsSet) return;

        if (content.controller is AnimatorController controller)
        {
            builderSettings.Layers[slot] = CompanionLayerContent.FromController(controller, mask);
        } else
        {
            warnings.Add($"[{slot}] '{content.controller.name}' is not an AnimatorController (an override controller is not supported). The layer was not added.");
        }
    }

    /// <summary>
    /// 既定の中身のクリップを、プロジェクトの中から名前で探す（SDK に同梱する既定の動き。作者のプロジェクトにある同じ名前のクリップも使う）
    /// </summary>
    static AnimationClip FindClip(string clipName)
    {
        if (string.IsNullOrEmpty(clipName)) return null;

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

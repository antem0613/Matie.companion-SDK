using System.Collections.Generic;
using Antem0613.MatieCoreSDK;
using UnityEditor;
using UnityEngine;

namespace Antem0613.MatieCompanionSDK.Emulator
{
    /// <summary>
    /// プレイモードに入ったら、シーンの作成中のキャラクター（CompanionDescripter を付けたもの）を疑似デスクトップの上で動かす（docs/sdk-emulator.md）。
    /// メニュー「Matie.companion/エミュレーター/プレイモードでエミュレートする」で切り替える。シーンには何も足さない
    /// </summary>
    static class EmulatorBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartIfEnabled()
        {
            if (!EmulatorPrefs.Enabled) return;

            var descriptors = Object.FindObjectsByType<CompanionDescripter>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            if (descriptors.Length == 0) return;
            if (descriptors.Length > 1)
            {
                Debug.LogWarning($"[CompanionEmulator] More than one character (CompanionDescripter) is in the scene. Emulating '{descriptors[0].name}' only.");
            }

            var character = descriptors[0];
            var animator = character.GetComponent<Animator>();

            //エディターがプレイモードに入る前に、アニメーションの設定をマージしたコントローラー（EmulatorControllerBuilder）
            RuntimeAnimatorController controller = null;
            string controllerPath = EmulatorPrefs.ControllerPath;
            if (!string.IsNullOrEmpty(controllerPath))
            {
                controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(controllerPath);
            }
            if (controller == null)
            {
                Debug.LogWarning("[CompanionEmulator] The merged controller was not found. The Animator's own controller is used.");
            }

            var settings = character.GetComponent<CompanionAnimationSettings>();

            //設定のコンポーネントの中身を、エクスポートと同じ処理でデータにする（spec/sdk.md §2.6）。エクスポートで止まる問題も、ここでは Console に出して動かす
            var data = new CompanionCharacterData();
            var issues = new List<CharacterPackageIssue>();
            CompanionAuthoring.WriteAll(character.gameObject, data, issues);
            foreach (var issue in issues)
            {
                if (issue.isError) Debug.LogError($"[CompanionEmulator] {issue}");
                else Debug.LogWarning($"[CompanionEmulator] {issue}");
            }

            var emulator = new GameObject("CompanionEmulator");
            var desktop = emulator.AddComponent<EmulatorDesktop>();
            desktop.Build();
            var compat = emulator.AddComponent<EmulatorCharacter>();
            compat.CharacterData = data;
            compat.Setup(character.transform, animator, desktop, controller, settings != null ? settings.actions : null);
        }
    }
}

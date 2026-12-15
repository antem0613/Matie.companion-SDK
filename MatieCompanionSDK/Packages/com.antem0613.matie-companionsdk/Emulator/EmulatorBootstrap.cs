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

            var emulator = new GameObject("CompanionEmulator");
            var desktop = emulator.AddComponent<EmulatorDesktop>();
            desktop.Build();
            var compat = emulator.AddComponent<EmulatorCharacter>();
            compat.Setup(character.transform, animator, desktop, controller, settings != null ? settings.actions : null);
        }
    }
}

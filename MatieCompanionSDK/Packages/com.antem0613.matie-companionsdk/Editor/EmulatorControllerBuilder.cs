using Antem0613.MatieCompanionSDK.Emulator;
using UnityEditor;
using UnityEngine;

/// <summary>
/// エミュレーターのために、プレイモードに入る前にシーンのキャラクターのアニメーションの設定をマージする（エクスポートと同じ CompanionControllerMerger）。
/// マージしたコントローラーのパスは EmulatorPrefs.ControllerPath でプレイモードへ渡す。メニューでエミュレーターを切り替える
/// </summary>
[InitializeOnLoad]
static class EmulatorControllerBuilder
{
    const string Folder = "Assets/CompanionSDKGenerated/Emulator";
    const string MenuEnabled = "Matie.companion/エミュレーター/プレイモードでエミュレートする";
    const string MenuShowWindow = "Matie.companion/エミュレーター/キャラクターのウィンドウの枠を表示する";

    static EmulatorControllerBuilder()
    {
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    static void OnPlayModeStateChanged(PlayModeStateChange change)
    {
        if (change != PlayModeStateChange.ExitingEditMode) return;

        EmulatorPrefs.ControllerPath = string.Empty;
        if (!EmulatorPrefs.Enabled) return;

        var descriptors = Object.FindObjectsByType<CompanionDescripter>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        if (descriptors.Length == 0) return;

        var character = descriptors[0];
        var animator = character.GetComponent<Animator>();
        if (animator == null) return;

        EnsureFolder();
        string path = $"{Folder}/{character.name}_emulator.controller";
        bool isHumanoid = animator.avatar != null && animator.avatar.isHuman;
        var face = CompanionFaceTools.Find(character.gameObject);
        var result = CompanionControllerMerger.Build(character.GetComponent<CompanionAnimationSettings>(), isHumanoid, path, face != null ? face.ExpressionClips() : null);
        if (result.Controller == null) return;

        //エクスポートで止まるエラーも、エミュレーターでは注意として出して動かす（確認しながら直せるように）
        foreach (var issue in result.Issues)
        {
            if (issue.isError) Debug.LogError($"[CompanionEmulator] {issue}");
            else Debug.LogWarning($"[CompanionEmulator] {issue}");
        }

        EmulatorPrefs.ControllerPath = path;
    }

    static void EnsureFolder()
    {
        if (AssetDatabase.IsValidFolder(Folder)) return;

        if (!AssetDatabase.IsValidFolder("Assets/CompanionSDKGenerated"))
        {
            AssetDatabase.CreateFolder("Assets", "CompanionSDKGenerated");
        }
        AssetDatabase.CreateFolder("Assets/CompanionSDKGenerated", "Emulator");
    }

    [MenuItem(MenuEnabled)]
    static void ToggleEnabled() => EmulatorPrefs.Enabled = !EmulatorPrefs.Enabled;

    [MenuItem(MenuEnabled, true)]
    static bool ToggleEnabledValidate()
    {
        Menu.SetChecked(MenuEnabled, EmulatorPrefs.Enabled);
        return true;
    }

    [MenuItem(MenuShowWindow)]
    static void ToggleShowWindow() => EmulatorPrefs.ShowCharacterWindow = !EmulatorPrefs.ShowCharacterWindow;

    [MenuItem(MenuShowWindow, true)]
    static bool ToggleShowWindowValidate()
    {
        Menu.SetChecked(MenuShowWindow, EmulatorPrefs.ShowCharacterWindow);
        return true;
    }
}

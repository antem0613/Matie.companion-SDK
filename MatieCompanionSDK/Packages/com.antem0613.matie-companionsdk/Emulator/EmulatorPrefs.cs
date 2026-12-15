using UnityEditor;

namespace Antem0613.MatieCompanionSDK.Emulator
{
    /// <summary>
    /// エミュレーターの設定（エディターの設定に保存する）と、エディターからプレイモードへ渡す値
    /// </summary>
    public static class EmulatorPrefs
    {
        const string EnabledKey = "Antem0613.MatieCompanionSDK.Emulator.Enabled";
        const string ShowCharacterWindowKey = "Antem0613.MatieCompanionSDK.Emulator.ShowCharacterWindow";
        const string ControllerPathKey = "Antem0613.MatieCompanionSDK.Emulator.ControllerPath";

        /// <summary>プレイモードに入ったときにエミュレートするか（既定は有効）</summary>
        public static bool Enabled
        {
            get => EditorPrefs.GetBool(EnabledKey, true);
            set => EditorPrefs.SetBool(EnabledKey, value);
        }

        /// <summary>キャラクターのウィンドウ（アプリの OS のウィンドウに当たる範囲）の枠を表示するか</summary>
        public static bool ShowCharacterWindow
        {
            get => EditorPrefs.GetBool(ShowCharacterWindowKey, true);
            set => EditorPrefs.SetBool(ShowCharacterWindowKey, value);
        }

        /// <summary>
        /// プレイモードに入る前に、エディターがマージしたコントローラーのアセットのパス（このエディターのセッションの間だけ保つ）
        /// </summary>
        public static string ControllerPath
        {
            get => SessionState.GetString(ControllerPathKey, string.Empty);
            set => SessionState.SetString(ControllerPathKey, value ?? string.Empty);
        }
    }
}

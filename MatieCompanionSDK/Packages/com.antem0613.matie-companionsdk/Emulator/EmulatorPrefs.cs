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
        const string ReplyEmotionKey = "Antem0613.MatieCompanionSDK.Emulator.ReplyEmotion";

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
        /// 会話の模倣で、返事に付ける感情（アプリではエージェントの応答の desktop_agent.emotion。Antem0613.MatieCoreSDK.CompanionEmotions の名前）。既定は neutral
        /// </summary>
        public static string ReplyEmotion
        {
            get => EditorPrefs.GetString(ReplyEmotionKey, "neutral");
            set => EditorPrefs.SetString(ReplyEmotionKey, value ?? "neutral");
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

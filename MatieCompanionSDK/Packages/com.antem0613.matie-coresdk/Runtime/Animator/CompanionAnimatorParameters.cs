namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// アプリ（DesktopAgent）がアニメーターに設定するパラメーター（spec/sdk.md §2.5）。
    /// 作者がコントローラーに足すパラメーターは、これらの名前（予約名）を使えない
    /// </summary>
    public static class CompanionAnimatorParameters
    {
        // 今の地面の行動（int）。値は GroundAction* の定数
        public const string GroundAction = "GroundAction";
        public const string IsOnWindow = "IsOnWindow";
        public const string IsGrabbed = "IsGrabbed";
        public const string IsFalling = "IsFalling";
        public const string IsSpeaking = "IsSpeaking";
        public const string IsThinking = "IsThinking";
        // 向き（int）。-1 左・0 正面・1 右
        public const string Facing = "Facing";
        // エージェントの作業内容（int）。0 は作業なし。番号の意味はエージェントが決める
        public const string AgentActivity = "AgentActivity";

        public const string OnClicked = "OnClicked";
        public const string OnTalkedTo = "OnTalkedTo";
        public const string OnLanded = "OnLanded";
        public const string OnSpawned = "OnSpawned";

        // 感情の表情（float）。表情のレイヤー（EmotionLayer）の Direct ブレンドツリーで、その感情のクリップにかける割合（0〜1）。名前は Emotion + 感情の名前（先頭を大文字）
        public const string EmotionNeutral = "EmotionNeutral";
        public const string EmotionHappy = "EmotionHappy";
        public const string EmotionAngry = "EmotionAngry";
        public const string EmotionSad = "EmotionSad";
        public const string EmotionRelaxed = "EmotionRelaxed";
        public const string EmotionSurprised = "EmotionSurprised";

        /// <summary>
        /// 感情の表情のクリップを重ねるレイヤーの名前（spec/sdk.md §2.8）。いちばん上に上書きで重ね、重みはアプリが、クリップのある感情の強さの合計にする
        /// </summary>
        public const string EmotionLayer = "Emotion";

        public const int GroundActionIdle = 0;
        public const int GroundActionWalk = 1;
        public const int GroundActionSit = 2;

        // 歩きのモーションの状態に付けるタグ（アプリは歩き終わりに、このタグの状態を抜けてから正面を向く）
        public const string WalkStateTag = "Walk";

        /// <summary>
        /// 予約名（アプリが設定するパラメーターの名前）
        /// </summary>
        public static readonly string[] ReservedNames =
        {
            GroundAction, IsOnWindow, IsGrabbed, IsFalling, IsSpeaking, IsThinking, Facing, AgentActivity,
            OnClicked, OnTalkedTo, OnLanded, OnSpawned,
            EmotionNeutral, EmotionHappy, EmotionAngry, EmotionSad, EmotionRelaxed, EmotionSurprised,
        };

        /// <summary>
        /// 感情（<see cref="CompanionEmotions"/> の名前）の表情のパラメーター名。知らない名前なら null
        /// </summary>
        public static string EmotionParameter(string emotion)
        {
            switch (CompanionEmotions.Normalize(emotion))
            {
                case CompanionEmotions.Neutral: return EmotionNeutral;
                case CompanionEmotions.Happy: return EmotionHappy;
                case CompanionEmotions.Angry: return EmotionAngry;
                case CompanionEmotions.Sad: return EmotionSad;
                case CompanionEmotions.Relaxed: return EmotionRelaxed;
                case CompanionEmotions.Surprised: return EmotionSurprised;
                default: return null;
            }
        }

        /// <summary>
        /// 予約名か（大文字と小文字を区別する。Animator のパラメーター名と同じ）
        /// </summary>
        public static bool IsReserved(string name)
        {
            return System.Array.IndexOf(ReservedNames, name) >= 0;
        }
    }
}

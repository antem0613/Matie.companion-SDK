namespace Antem0613.MatieCoreSDK.Editor
{
    /// <summary>
    /// 既定の中身が使うクリップの名前と構成（DesktopAgent の既定のコントローラーと、SDK のマージで共通）。
    /// クリップは名前で探す（探し方は CompanionControllerBuilder.Settings.FindClip。DesktopAgent は KAWAII ANIMATIONS から、SDK は同梱の既定の動きから）。
    /// 今の名前は KAWAII ANIMATIONS のもの。実装手順 6-0 で自作の動きに差し替えるときは、ここを変える
    /// </summary>
    public static class CompanionDefaultMotions
    {
        // 状態の中で動きを選ぶパラメーター（中身の一部。アプリは読まない）
        public const string IdleIndex = "IdleIndex";
        public const string SitStyleIndex = "SitStyleIndex";
        public const string SitMotionIndex = "SitMotionIndex";

        // 待機: Hub で待ちながら次の動きを選び、選んだ動きを 1 回再生して Hub に戻る
        public const string IdleHub = "KA_Idle09_Waiting";
        public static readonly string[] Idles =
        {
            "KA_Idle01_breathing", "KA_Idle02_LookLeftAndRight", "KA_Idle03_LookAtHands", "KA_Idle04_LookAtFeet",
            "KA_Idle05_Stretch", "KA_Idle06_JumpAround", "KA_Idle08_ComeUpWithAnIdea", "KA_Idle09_Waiting",
            "KA_Idle11_LookingBack", "KA_Idle12_LeaningForward", "KA_Idle16_WaveHands", "KA_Idle20_TriplePose",
            "KA_Idle30_Stretch2", "KA_Idle32_LeanAgainst", "KA_Idle40_CrossLegs", "KA_Idle43_HandOnHip",
            "KA_Idle45_WaveHandSlightly", "KA_Idle70_ChangeClothes", "KA_Idle71_CatPose", "KA_Idle72_LeanForward",
            "KA_Idle73_IdolPose", "KA_Idle74_Cheer", "KA_Idle77_ChangeClothes2",
        };

        public const string Walk = "KA_Walk01";
        public const string Grabbed = "KA_Jump01_Start";
        public const string Falling = "KA_Jump01_Loop";
        public const string Landing = "KA_Jump01_End";

        /// <summary>
        /// 座りの系統。座る動き（Enter）→ Hub（座ったまま。系統の中の動きを選ぶ）→ 立つ動き（Exit）。
        /// Motions は系統の中の動きで、それぞれ「名前_Start」「名前_Loop」「名前_End」のクリップを使う
        /// </summary>
        public sealed class SitStyle
        {
            public string Name;
            public float Weight;
            public string EnterClip;
            public string HubClip;
            public string ExitClip;
            // 座りの Y オフセット（モデルのローカルの長さ）。null なら変えない
            public float? YOffset;
            public string[] Motions = new string[0];
        }

        public static readonly SitStyle[] SitStyles =
        {
            new SitStyle
            {
                Name = "Sit", Weight = 1f, EnterClip = "KA_Sit_Start", HubClip = "KA_Sit_LookingAround", ExitClip = "KA_Sit_End",
                Motions = new[] { "KA_Sit_CrossLegged", "KA_Sit_CrossLegs", "KA_Sit_FeelListless", "KA_Sit_LookAtToes", "KA_Sit_SwingingLegs", "KA_Sit_WithBothLegsUp" },
            },
            new SitStyle
            {
                Name = "Sleep", Weight = 1f, EnterClip = "KA_Sleep_Start", HubClip = "KA_Sleep_BendOneKnee", ExitClip = "KA_Sleep_End", YOffset = -0.45f,
                Motions = new[] { "KA_Sleep_BendOneKnee", "KA_Sleep_CurlUpSideways", "KA_Sleep_FaceDown", "KA_Sleep_Sit-Up", "KA_Sleep_Stretch", "KA_Sleep_TurnToTheSide" },
            },
            new SitStyle { Name = "SitChair", Weight = 1f / 3f, EnterClip = "KA_Idle10_Sit_Start", HubClip = "KA_Idle10_Sit_Loop", ExitClip = "KA_Idle10_Sit_End", YOffset = -0.07f },
            new SitStyle { Name = "SitFloor", Weight = 1f / 3f, EnterClip = "KA_Idle46_SitFloor_Start", HubClip = "KA_Idle46_SitFloor_Loop", ExitClip = "KA_Idle46_SitFloor_End", YOffset = -0.07f },
            new SitStyle { Name = "Seiza", Weight = 1f / 3f, EnterClip = "KA_Idle53_Seiza_Start", HubClip = "KA_Idle53_Seiza_Loop1", ExitClip = "KA_Idle53_Seiza_End", YOffset = -0.07f },
        };
    }
}

using UnityEditor;
using UnityEngine;

namespace Antem0613.MatieCoreSDK.Editor
{
    /// <summary>
    /// 既定の中身が使うクリップの名前と構成（DesktopAgent の既定のコントローラーと、SDK のマージで共通）。
    /// クリップは MatieCoreSDK に同梱する自作の動き（ClipFolder）。探し方は CompanionControllerBuilder.Settings.FindClip で、
    /// DesktopAgent も SDK も FindClip（ClipFolder から名前で読む）を使う
    /// </summary>
    public static class CompanionDefaultMotions
    {
        /// <summary>既定の動きのクリップを置くフォルダー（MatieCoreSDK のパッケージの中。「名前.anim」）</summary>
        public const string ClipFolder = "Packages/com.antem0613.matie-coresdk/Runtime/Animations";

        /// <summary>
        /// 既定の動きのクリップを ClipFolder から名前で読む。なければ null。
        /// 名前（Idle・Walk など）がほかのアセットと重なっても、同梱のものだけを使う
        /// </summary>
        public static AnimationClip FindClip(string clipName)
        {
            if (string.IsNullOrEmpty(clipName)) return null;
            return AssetDatabase.LoadAssetAtPath<AnimationClip>($"{ClipFolder}/{clipName}.anim");
        }

        // 状態の中で動きを選ぶパラメーター（中身の一部。アプリは読まない）
        public const string IdleIndex = "IdleIndex";
        public const string SitStyleIndex = "SitStyleIndex";
        public const string SitMotionIndex = "SitMotionIndex";

        // 待機: Hub で待ちながら次の動きを選び、選んだ動きを 1 回再生して Hub に戻る。今は Hub の 1 本だけ（Idles が空なら Hub を繰り返す）
        public const string IdleHub = "Idle";
        public static readonly string[] Idles = new string[0];

        public const string Walk = "Walk";
        public const string Grabbed = "Grabbed";
        public const string Falling = "Fall";
        public const string Landing = "Land";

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
            // 縁に座って脚を垂らす（地面・ウィンドウの上で共通）
            new SitStyle { Name = "Sit", Weight = 1f, EnterClip = "Sit_Start", HubClip = "Sit_Loop", ExitClip = "Sit_End" },
        };
    }
}

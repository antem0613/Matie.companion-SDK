using System;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// キャラクターの行動の選び方（DesktopAgent の spec/sdk.md §2.5「ランダム」）。companion_data に入れて受け渡す。JsonUtility 互換。
    /// <see cref="enabled"/> が false なら、アプリは自分の既定値を使う（この設定がない古い companion_data も同じ）
    /// </summary>
    [Serializable]
    public class CompanionActionSettings
    {
        /// <summary>
        /// 1 つの行動の重みと幅。重みは次の行動を選ぶときの比（0 ならその行動を選ばない）。
        /// 幅は、待機・座りでは続ける秒数、歩きでは歩く距離（画面のピクセル）
        /// </summary>
        [Serializable]
        public class ActionRange
        {
            public float weight = 1f;
            public float min;
            public float max;

            public ActionRange()
            {
            }

            public ActionRange(float weight, float min, float max)
            {
                this.weight = weight;
                this.min = min;
                this.max = max;
            }
        }

        /// <summary>この設定を使うか。false ならアプリの既定値</summary>
        public bool enabled;

        /// <summary>待機（幅は続ける秒数）</summary>
        public ActionRange idle = new ActionRange(1f, 60f, 300f);

        /// <summary>座り（幅は続ける秒数）</summary>
        public ActionRange sit = new ActionRange(1f, 60f, 300f);

        /// <summary>歩き（幅は歩く距離。画面のピクセル）</summary>
        public ActionRange walk = new ActionRange(1f, 200f, 520f);
    }
}

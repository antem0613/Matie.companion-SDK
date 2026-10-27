namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// 重み付きのランダムな選択（<see cref="RandomMotionSelector"/> の選び方）。
    /// 候補の番号は、どこで選んでも同じ意味になる（候補 i を選んだら i を返す）
    /// </summary>
    public static class WeightedRandomPicker
    {
        /// <summary>「とどまる」を選んだときの値</summary>
        public const int Stay = -1;

        /// <summary>
        /// 候補を選ぶ。
        /// </summary>
        /// <param name="weights">候補ごとの重み（0 以下は選ばない）</param>
        /// <param name="stayWeight">「とどまる」の重み（0 以下は選ばない）</param>
        /// <param name="exclude">選ばない候補（直前と同じものを避けるとき。避けないなら負の値）</param>
        /// <param name="random01">0 以上 1 未満の乱数</param>
        /// <returns>候補の番号。「とどまる」なら <see cref="Stay"/>。選べる候補がなければ <see cref="Stay"/></returns>
        public static int Pick(float[] weights, float stayWeight, int exclude, float random01)
        {
            float total = stayWeight > 0f ? stayWeight : 0f;
            int count = weights != null ? weights.Length : 0;
            for (int i = 0; i < count; i++)
            {
                if (i != exclude && weights[i] > 0f) total += weights[i];
            }

            if (total <= 0f) return Stay;

            float roll = random01 * total;
            for (int i = 0; i < count; i++)
            {
                if (i == exclude || weights[i] <= 0f) continue;

                if (roll < weights[i]) return i;
                roll -= weights[i];
            }

            return Stay;
        }
    }
}

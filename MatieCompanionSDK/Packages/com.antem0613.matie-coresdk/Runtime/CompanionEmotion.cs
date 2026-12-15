using System;
using System.Collections.Generic;
using UnityEngine;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// 感情の種類（DesktopAgent の spec/services.md §8 の desktop_agent.emotion。VRM の表情の 5 つと neutral）。
    /// 名前はエージェントの応答・companion_data で使う文字列（小文字）
    /// </summary>
    public static class CompanionEmotions
    {
        public const string Neutral = "neutral";
        public const string Happy = "happy";
        public const string Angry = "angry";
        public const string Sad = "sad";
        public const string Relaxed = "relaxed";
        public const string Surprised = "surprised";

        /// <summary>すべての種類（この順で扱う）</summary>
        public static readonly string[] All = { Neutral, Happy, Angry, Sad, Relaxed, Surprised };

        /// <summary>名前（大文字・小文字は問わない）を決まった綴りにする。知らない名前なら null</summary>
        public static string Normalize(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            string trimmed = name.Trim();
            foreach (var emotion in All)
            {
                if (string.Equals(emotion, trimmed, StringComparison.OrdinalIgnoreCase)) return emotion;
            }
            return null;
        }

        /// <summary>種類の番号（<see cref="All"/> の位置）。知らない名前なら -1</summary>
        public static int IndexOf(string name)
        {
            string normalized = Normalize(name);
            return normalized == null ? -1 : Array.IndexOf(All, normalized);
        }
    }

    /// <summary>
    /// 感情ごとの強さ（0〜1）。エージェントの応答の desktop_agent.emotion を読んだもの。
    /// 表情は、各感情の表情を強さの割合で混ぜて出す（<see cref="Normalized"/>）。JsonUtility 互換（プロセス間のメッセージで送る）
    /// </summary>
    [Serializable]
    public class CompanionEmotionScores
    {
        public float neutral;
        public float happy;
        public float angry;
        public float sad;
        public float relaxed;
        public float surprised;

        public CompanionEmotionScores()
        {
        }

        /// <summary>1 つの感情だけを強さ value にする</summary>
        public static CompanionEmotionScores Single(string emotion, float value = 1f)
        {
            var scores = new CompanionEmotionScores();
            scores.Set(emotion, value);
            return scores;
        }

        /// <summary>名前と強さの組から作る。知らない名前・数でない値は無視する。1 つも読めなければ null</summary>
        public static CompanionEmotionScores FromPairs(IEnumerable<KeyValuePair<string, float>> pairs)
        {
            if (pairs == null) return null;

            var scores = new CompanionEmotionScores();
            bool any = false;
            foreach (var pair in pairs)
            {
                if (CompanionEmotions.Normalize(pair.Key) == null || float.IsNaN(pair.Value) || float.IsInfinity(pair.Value)) continue;
                scores.Set(pair.Key, pair.Value);
                any = true;
            }
            return any ? scores : null;
        }

        public float Get(string emotion)
        {
            switch (CompanionEmotions.Normalize(emotion))
            {
                case CompanionEmotions.Neutral: return neutral;
                case CompanionEmotions.Happy: return happy;
                case CompanionEmotions.Angry: return angry;
                case CompanionEmotions.Sad: return sad;
                case CompanionEmotions.Relaxed: return relaxed;
                case CompanionEmotions.Surprised: return surprised;
                default: return 0f;
            }
        }

        public void Set(string emotion, float value)
        {
            switch (CompanionEmotions.Normalize(emotion))
            {
                case CompanionEmotions.Neutral: neutral = value; break;
                case CompanionEmotions.Happy: happy = value; break;
                case CompanionEmotions.Angry: angry = value; break;
                case CompanionEmotions.Sad: sad = value; break;
                case CompanionEmotions.Relaxed: relaxed = value; break;
                case CompanionEmotions.Surprised: surprised = value; break;
            }
        }

        /// <summary>
        /// 表情に使う強さにする。それぞれを 0〜1 にし、合計が 1 を超えるときは合計が 1 になるよう割る
        /// （「うれしい 0.9・驚き 0.8」のような合計の大きい値で、表情が足し合わさって崩れないように）
        /// </summary>
        public CompanionEmotionScores Normalized()
        {
            var result = new CompanionEmotionScores();
            float sum = 0f;
            foreach (var emotion in CompanionEmotions.All)
            {
                float value = Mathf.Clamp01(Get(emotion));
                result.Set(emotion, value);
                sum += value;
            }

            if (sum > 1f)
            {
                foreach (var emotion in CompanionEmotions.All) result.Set(emotion, result.Get(emotion) / sum);
            }
            return result;
        }

        /// <summary>いちばん強い感情（同じなら <see cref="CompanionEmotions.All"/> の先のもの）。すべて 0 なら neutral</summary>
        public string Dominant()
        {
            string best = CompanionEmotions.Neutral;
            float bestValue = 0f;
            foreach (var emotion in CompanionEmotions.All)
            {
                float value = Get(emotion);
                if (value > bestValue)
                {
                    best = emotion;
                    bestValue = value;
                }
            }
            return best;
        }

        public override string ToString()
        {
            return $"neutral={neutral:0.##}, happy={happy:0.##}, angry={angry:0.##}, sad={sad:0.##}, relaxed={relaxed:0.##}, surprised={surprised:0.##}";
        }
    }
}

using System;
using System.Collections.Generic;
using System.Text;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// 起動ワードを音声認識モデル（Vosk 等）の語彙で表現するためのユーティリティ。
    /// 小型モデルは実行時に語彙を追加できないため、語彙にない語句は語彙内の単語の並びに分解して grammar に登録する。
    /// 音声認識エンジンには依存せず、語彙の判定は呼び出し側から関数で受け取る。
    /// </summary>
    public static class WakeWordVocabulary
    {
        /// <summary>分解時に試す 1 単語の最大文字数。</summary>
        public const int MaxSegmentLength = 12;

        /// <summary>
        /// 語彙での表現結果。
        /// </summary>
        public readonly struct Resolution
        {
            /// <summary>grammar に登録する語句（単語を空白区切り）。表現できない場合は null。</summary>
            public readonly string GrammarPhrase;

            /// <summary>分解後の単語数。表現できない場合は 0。</summary>
            public readonly int WordCount;

            /// <summary>元の語句がそのまま語彙内だったか。</summary>
            public readonly bool IsExactMatch;

            public bool IsRepresentable => GrammarPhrase != null;

            public Resolution(string grammarPhrase, int wordCount, bool isExactMatch)
            {
                GrammarPhrase = grammarPhrase;
                WordCount = wordCount;
                IsExactMatch = isExactMatch;
            }
        }

        /// <summary>
        /// 語句を語彙内の単語の並びで表現する。
        /// 空白区切りの各単語がすべて語彙内ならそのまま使い、そうでなければ元の表記・カタカナ・ひらがなの各表記で
        /// 分割数が最少になる分解を探す。
        /// </summary>
        /// <param name="phrase">起動ワード。</param>
        /// <param name="isInVocabulary">単語が語彙に含まれるかを返す関数。</param>
        public static Resolution Resolve(string phrase, Func<string, bool> isInVocabulary)
        {
            if (isInVocabulary == null) throw new ArgumentNullException(nameof(isInVocabulary));

            string key = ToGrammarKey(phrase);
            if (key.Length == 0)
            {
                return default;
            }

            string[] words = key.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (Array.TrueForAll(words, w => isInVocabulary(w)))
            {
                return new Resolution(string.Join(" ", words), words.Length, true);
            }

            string compact = string.Concat(words);
            List<string> best = null;
            foreach (string variant in new[] { compact, ToKatakana(compact), ToHiragana(compact) })
            {
                var segments = Segment(variant, isInVocabulary);
                if (segments != null && (best == null || segments.Count < best.Count))
                {
                    best = segments;
                }
            }

            return best == null
                ? default
                : new Resolution(string.Join(" ", best), best.Count, false);
        }

        /// <summary>
        /// grammar 登録・キャッシュのキーとして使う形に整える（NFKC 正規化・前後空白除去・小文字化）。
        /// </summary>
        public static string ToGrammarKey(string phrase)
        {
            if (string.IsNullOrWhiteSpace(phrase))
            {
                return string.Empty;
            }

            return phrase.Normalize(NormalizationForm.FormKC).Trim().ToLowerInvariant();
        }

        /// <summary>
        /// 認識結果と起動ワードを照合するための正規化。空白・句読点・長音符・促音を除去し、
        /// 小文字化・全角英数の半角化・カタカナのひらがな化を行う（例: 'ルックス' と 'るくす' を同一視する）。
        /// </summary>
        public static string NormalizeForMatch(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            var builder = new StringBuilder(text.Length);
            foreach (char raw in text.Normalize(NormalizationForm.FormKC))
            {
                if (char.IsWhiteSpace(raw) || char.IsPunctuation(raw) || raw == 'ー' || raw == '〜')
                {
                    continue;
                }

                char ch = char.ToLowerInvariant(raw);
                if (ch >= 'ァ' && ch <= 'ヶ')
                {
                    ch = (char)(ch - 0x60);
                }

                if (ch == 'っ')
                {
                    continue;
                }

                builder.Append(ch);
            }

            return builder.ToString();
        }

        /// <summary>ひらがなをカタカナへ変換する。</summary>
        public static string ToKatakana(string text)
        {
            var chars = text.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (chars[i] >= 'ぁ' && chars[i] <= 'ゖ') chars[i] = (char)(chars[i] + 0x60);
            }
            return new string(chars);
        }

        /// <summary>カタカナをひらがなへ変換する。</summary>
        public static string ToHiragana(string text)
        {
            var chars = text.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (chars[i] >= 'ァ' && chars[i] <= 'ヶ') chars[i] = (char)(chars[i] - 0x60);
            }
            return new string(chars);
        }

        /// <summary>
        /// 文字列を語彙内の単語の並びに分割する（動的計画法で分割数を最少化）。分割できない場合は null。
        /// </summary>
        private static List<string> Segment(string text, Func<string, bool> isInVocabulary)
        {
            int n = text.Length;
            if (n == 0)
            {
                return null;
            }

            var cost = new int[n + 1];
            var prev = new int[n + 1];
            for (int i = 1; i <= n; i++) cost[i] = int.MaxValue;

            for (int i = 1; i <= n; i++)
            {
                for (int j = Math.Max(0, i - MaxSegmentLength); j < i; j++)
                {
                    if (cost[j] == int.MaxValue || cost[j] + 1 >= cost[i])
                    {
                        continue;
                    }

                    if (isInVocabulary(text.Substring(j, i - j)))
                    {
                        cost[i] = cost[j] + 1;
                        prev[i] = j;
                    }
                }
            }

            if (cost[n] == int.MaxValue)
            {
                return null;
            }

            var segments = new List<string>();
            for (int i = n; i > 0; i = prev[i])
            {
                segments.Add(text.Substring(prev[i], i - prev[i]));
            }
            segments.Reverse();
            return segments;
        }
    }
}

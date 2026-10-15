using System;
using System.Collections.Generic;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// キャラクターを音声で呼び出すための起動ワード。言語ごとに別の音声認識モデルで検出する。
    /// </summary>
    [Serializable]
    public class WakeWord
    {
        /// <summary>日本語。</summary>
        public const string LanguageJapanese = "ja";
        /// <summary>英語。</summary>
        public const string LanguageEnglish = "en";

        /// <summary>言語コード（"ja" / "en"）。</summary>
        public string language = LanguageJapanese;

        /// <summary>起動ワードの語句（例: "ルクス", "lux"）。</summary>
        public string phrase = "";

        public WakeWord()
        {
        }

        public WakeWord(string language, string phrase)
        {
            this.language = language;
            this.phrase = phrase;
        }

        /// <summary>
        /// 名前から既定の起動ワードを生成する。英字のみの名前は英語、それ以外は日本語として扱う。
        /// </summary>
        public static List<WakeWord> CreateDefaults(string name)
        {
            var result = new List<WakeWord>();
            if (string.IsNullOrWhiteSpace(name))
            {
                return result;
            }

            string trimmed = name.Trim();
            result.Add(new WakeWord(GuessLanguage(trimmed), trimmed));
            return result;
        }

        /// <summary>
        /// 語句の言語を推定する。ASCII の英字・空白・記号のみで構成される場合は英語、それ以外は日本語。
        /// </summary>
        public static string GuessLanguage(string phrase)
        {
            if (string.IsNullOrEmpty(phrase))
            {
                return LanguageJapanese;
            }

            bool hasLetter = false;
            foreach (char ch in phrase)
            {
                if (ch > 0x7F)
                {
                    return LanguageJapanese;
                }

                if (char.IsLetter(ch))
                {
                    hasLetter = true;
                }
            }

            return hasLetter ? LanguageEnglish : LanguageJapanese;
        }
    }
}

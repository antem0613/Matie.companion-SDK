using System;
using System.Collections.Generic;
using System.IO;
using Antem0613.MatieCoreSDK;
using UnityEngine;

/// <summary>
/// 起動ワードが DesktopAgent の音声認識（Vosk のキーワード検出）で扱えるかをエクスポート前に検証する。
/// 語彙リスト（Editor/Vocabulary/&lt;言語&gt;.txt、1行1単語）は DesktopAgent が使用する Vosk モデルの
/// graph/words.txt から単語のみを抽出したもの。分解ロジックは DesktopAgent と同じ MatieCoreSDK の
/// <see cref="WakeWordVocabulary"/> を使用するため、ここでの結果がそのまま実行時の挙動になる。
/// </summary>
public static class WakeWordValidator
{
    private const string VocabularyFolder = "Packages/com.antem0613.matie-companionsdk/Editor/Vocabulary";

    /// <summary>これ以下の文字数（照合用に正規化した後）の起動ワードは、会話中の誤検出が起きやすいとみなす。</summary>
    private const int ShortPhraseLength = 2;

    /// <summary>この単語数以上に分解された起動ワードは、誤検出が増えやすいとみなす。</summary>
    private const int ManySegmentsThreshold = 3;

    private static readonly Dictionary<string, HashSet<string>> s_vocabularyCache = new Dictionary<string, HashSet<string>>();

    public enum Severity
    {
        Ok,
        Warning,
        Error,
    }

    /// <summary>1つの起動ワードの検証結果。</summary>
    public readonly struct Result
    {
        public readonly Severity Severity;
        /// <summary>入力欄の横に表示する短い説明（例: "→ ゆい ちゃん（2語）"）。</summary>
        public readonly string Preview;
        /// <summary>エラー一覧に表示する説明。問題がない場合は null。</summary>
        public readonly string Message;

        public Result(Severity severity, string preview, string message)
        {
            Severity = severity;
            Preview = preview;
            Message = message;
        }
    }

    /// <summary>指定した言語の語彙リストが同梱されているか。</summary>
    public static bool HasVocabulary(string language) => LoadVocabulary(language) != null;

    /// <summary>
    /// 起動ワードを検証する。語彙リストがない言語は検証できないため Warning を返す。
    /// </summary>
    public static Result Validate(WakeWord wakeWord)
    {
        if (wakeWord == null || string.IsNullOrWhiteSpace(wakeWord.phrase))
        {
            return new Result(Severity.Warning, "（空）", "起動ワードが空です（出力時に除外されます）");
        }

        string phrase = wakeWord.phrase.Trim();
        string language = string.IsNullOrWhiteSpace(wakeWord.language) ? WakeWord.LanguageJapanese : wakeWord.language;

        if (language == WakeWord.LanguageEnglish && WakeWord.GuessLanguage(phrase) != WakeWord.LanguageEnglish)
        {
            return new Result(Severity.Warning, "言語の不一致",
                $"起動ワード「{phrase}」は英字以外を含みますが、言語が en になっています");
        }

        var vocabulary = LoadVocabulary(language);
        if (vocabulary == null)
        {
            return new Result(Severity.Warning, "未検証",
                $"言語 '{language}' の語彙リストが SDK にないため、起動ワード「{phrase}」を検証できません");
        }

        var resolution = WakeWordVocabulary.Resolve(phrase, vocabulary.Contains);
        if (!resolution.IsRepresentable)
        {
            string hint = language == WakeWord.LanguageJapanese && WakeWord.GuessLanguage(phrase) == WakeWord.LanguageEnglish
                ? "（英字の名前は言語を en にするか、カタカナの読みを追加してください）"
                : "（読みをひらがな・カタカナで追加してください）";
            return new Result(Severity.Error, "× 認識できません",
                $"起動ワード「{phrase}」は {language} の音声認識モデルで認識できません{hint}");
        }

        string preview = resolution.IsExactMatch
            ? $"→ {resolution.GrammarPhrase}"
            : $"→ {resolution.GrammarPhrase}（{resolution.WordCount}語）";

        if (WakeWordVocabulary.NormalizeForMatch(phrase).Length <= ShortPhraseLength)
        {
            return new Result(Severity.Warning, preview,
                $"起動ワード「{phrase}」は短いため、会話中に誤って反応する可能性があります");
        }

        if (resolution.WordCount >= ManySegmentsThreshold || HasSingleCharacterSegment(resolution.GrammarPhrase, resolution.WordCount))
        {
            return new Result(Severity.Warning, preview,
                $"起動ワード「{phrase}」は細かい単語（{resolution.GrammarPhrase}）に分解されるため、誤検出が増える可能性があります");
        }

        return new Result(Severity.Ok, preview, null);
    }

    private static bool HasSingleCharacterSegment(string grammarPhrase, int wordCount)
    {
        if (wordCount <= 1)
        {
            return false;
        }

        foreach (string word in grammarPhrase.Split(' '))
        {
            if (word.Length <= 1) return true;
        }

        return false;
    }

    private static HashSet<string> LoadVocabulary(string language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            return null;
        }

        if (s_vocabularyCache.TryGetValue(language, out var cached))
        {
            return cached;
        }

        HashSet<string> vocabulary = null;
        string path = Path.GetFullPath($"{VocabularyFolder}/{language}.txt");
        if (File.Exists(path))
        {
            try
            {
                vocabulary = new HashSet<string>(StringComparer.Ordinal);
                foreach (string line in File.ReadLines(path))
                {
                    string word = line.Trim();
                    if (word.Length > 0) vocabulary.Add(word);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[WakeWordValidator] 語彙リストの読み込みに失敗しました: {path}\n{ex.Message}");
                vocabulary = null;
            }
        }

        // 見つからない場合も null をキャッシュし、毎回のファイルアクセスを避ける
        s_vocabularyCache[language] = vocabulary;
        return vocabulary;
    }
}

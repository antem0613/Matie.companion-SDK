using System;
using System.Collections.Generic;
using System.IO;
using Antem0613.MatieCoreSDK;
using UnityEngine;

/// <summary>
/// エクスポートしたときの入力内容を、キャラクターの UUID ごとにプロジェクト内のファイルへ保存する（DesktopAgent の spec/data.md §3）。
/// CompanionDescripter を外した・別のモデルに付け替えた場合でも、CompanionSDK_Exporter から入力内容と UUID を復元できる
/// （同じ UUID で出力すれば、アプリでは同じキャラクターとして上書きされる）。
/// </summary>
public static class CompanionExportCache
{
    public const string Folder = "Assets/CompanionSDKGenerated/ExportCache";

    [Serializable]
    public class Entry
    {
        public string characterUuid = "";
        public string characterName = "";
        public string callName = "";
        public string personalityPrompt = "";
        /// <summary>ポートレートのアセットのパス（プロジェクト内。なければ空）。</summary>
        public string portraitAssetPath = "";
        public string ttsServiceId = "";
        public string ttsSpeakerId = "";
        public int ttsStyleId = 0;
        public string agentServiceId = "";
        public List<WakeWord> wakeWords = new List<WakeWord>();
        public List<string> greetings = new List<string>();
        /// <summary>出力したターゲットの名前（一覧の表示用）。</summary>
        public string targetName = "";
        /// <summary>出力した日時（UTC、ISO 8601）。</summary>
        public string exportedAtUtc = "";

        /// <summary>一覧に出す名前。</summary>
        public string Label
        {
            get
            {
                string name = string.IsNullOrWhiteSpace(characterName) ? targetName : characterName;
                string date = DateTime.TryParse(exportedAtUtc, null, System.Globalization.DateTimeStyles.RoundtripKind, out var time)
                    ? time.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
                    : "?";
                string shortId = characterUuid.Length >= 8 ? characterUuid.Substring(0, 8) : characterUuid;
                return $"{name}（{shortId}…、{date}）";
            }
        }
    }

    public static string GetPath(string characterUuid) => $"{Folder}/{characterUuid}.json";

    /// <summary>保存する（同じ UUID のものは置き換える）。失敗したら警告を出して false。</summary>
    public static bool Save(Entry entry)
    {
        if (entry == null || !Guid.TryParseExact(entry.characterUuid, "D", out _)) return false;

        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(GetPath(entry.characterUuid), JsonUtility.ToJson(entry, true));
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"{nameof(CompanionExportCache)}: 入力内容を保存できませんでした: {ex.Message}");
            return false;
        }
    }

    /// <summary>保存済みのものを、新しく出力した順に返す。読めないファイルは飛ばす。</summary>
    public static List<Entry> LoadAll()
    {
        var result = new List<Entry>();
        if (!Directory.Exists(Folder)) return result;

        foreach (var path in Directory.GetFiles(Folder, "*.json"))
        {
            try
            {
                var entry = JsonUtility.FromJson<Entry>(File.ReadAllText(path));
                if (entry != null && Guid.TryParseExact(entry.characterUuid, "D", out _)) result.Add(entry);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"{nameof(CompanionExportCache)}: 読めないファイルを飛ばしました: {path} ({ex.Message})");
            }
        }

        result.Sort((a, b) => string.CompareOrdinal(b.exportedAtUtc, a.exportedAtUtc));
        return result;
    }
}

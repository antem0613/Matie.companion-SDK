using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// DesktopAgent のデータフォルダ（persistentDataPath）の決まりごと。SDK はここからアプリの設定ファイルとキャラクターの一覧を直接読む
    /// （DesktopAgent の spec/sdk.md §2.4、spec/data.md §3）。
    /// </summary>
    public static class DesktopAgentDataLayout
    {
        public const string SettingsRelativePath = "Settings/application_settings.json";
        public const string CharacterIndexRelativePath = "Characters/index.json";
        public const string ProductFolderName = "DesktopAgent";

        /// <summary>
        /// LocalLow の下の会社名のフォルダ（Player Settings の Company Name は jp.antem0613。
        /// persistentDataPath では . が _ に置き換わる環境があるため、両方を探す）。
        /// </summary>
        public static readonly string[] CompanyFolderNames = { "jp_antem0613", "jp.antem0613" };

        /// <summary>データフォルダの候補（存在するかは確かめない）。</summary>
        public static List<string> GetCandidateFolders(string localLowPath)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(localLowPath)) return result;

            foreach (var company in CompanyFolderNames)
            {
                result.Add(Path.Combine(localLowPath, company, ProductFolderName));
            }

            return result;
        }

        /// <summary>候補のうち、設定ファイルがあり、最も新しく更新されたフォルダ。なければ null。</summary>
        public static string FindDataFolder(string localLowPath)
        {
            string found = null;
            DateTime foundTime = DateTime.MinValue;
            foreach (var folder in GetCandidateFolders(localLowPath))
            {
                string settingsPath = Path.Combine(folder, SettingsRelativePath);
                if (!File.Exists(settingsPath)) continue;

                DateTime time = File.GetLastWriteTimeUtc(settingsPath);
                if (found == null || time > foundTime)
                {
                    found = folder;
                    foundTime = time;
                }
            }

            return found;
        }
    }

    /// <summary>アプリに登録済みのサービス（設定ファイルの services[] のうち、SDK が使う項目）。</summary>
    [Serializable]
    public class DesktopAgentService
    {
        public string id = "";
        public string displayName = "";
        public string role = "";

        /// <summary>一覧に出す名前（表示名と id）。</summary>
        public string Label => string.IsNullOrWhiteSpace(displayName) || displayName == id ? id : $"{displayName} ({id})";
    }

    /// <summary>アプリに読み込み済みのキャラクター（Characters/index.json のうち、SDK が使う項目）。</summary>
    [Serializable]
    public class DesktopAgentCharacter
    {
        public string characterUuid = "";
        public string displayName = "";
    }

    /// <summary>
    /// SDK が読む DesktopAgent のデータ: 登録済みのサービス（TTS・エージェントの既定値の選択肢）と、
    /// 読み込み済みのキャラクターの UUID（エクスポート時の上書きの確認）。JsonUtility で読み、知らない項目は無視する。
    /// </summary>
    public class DesktopAgentAppData
    {
        public const string RoleTts = "TTS";
        public const string RoleAgent = "AGENT";

        [Serializable]
        private class SettingsDocument
        {
            public List<DesktopAgentService> services = new List<DesktopAgentService>();
        }

        [Serializable]
        private class IndexDocument
        {
            public List<DesktopAgentCharacter> characters = new List<DesktopAgentCharacter>();
        }

        public List<DesktopAgentService> Services { get; } = new List<DesktopAgentService>();
        public List<DesktopAgentCharacter> Characters { get; } = new List<DesktopAgentCharacter>();

        /// <summary>読み込みで起きた問題（読めなかったファイルなど）。空なら問題なし。</summary>
        public List<string> Problems { get; } = new List<string>();

        /// <summary>
        /// 設定ファイルとキャラクターの一覧の JSON から作る。どちらも null・空でもよい（その部分を空として扱う）。
        /// 壊れた JSON は <see cref="Problems"/> に記録して空として扱う。
        /// </summary>
        public static DesktopAgentAppData Parse(string settingsJson, string indexJson)
        {
            var data = new DesktopAgentAppData();

            if (!string.IsNullOrWhiteSpace(settingsJson))
            {
                try
                {
                    var settings = JsonUtility.FromJson<SettingsDocument>(settingsJson);
                    foreach (var service in settings?.services ?? new List<DesktopAgentService>())
                    {
                        if (service != null && !string.IsNullOrWhiteSpace(service.id)) data.Services.Add(service);
                    }
                }
                catch (Exception ex)
                {
                    data.Problems.Add($"{DesktopAgentDataLayout.SettingsRelativePath}: {ex.Message}");
                }
            }

            if (!string.IsNullOrWhiteSpace(indexJson))
            {
                try
                {
                    var index = JsonUtility.FromJson<IndexDocument>(indexJson);
                    foreach (var character in index?.characters ?? new List<DesktopAgentCharacter>())
                    {
                        if (character != null && !string.IsNullOrWhiteSpace(character.characterUuid)) data.Characters.Add(character);
                    }
                }
                catch (Exception ex)
                {
                    data.Problems.Add($"{DesktopAgentDataLayout.CharacterIndexRelativePath}: {ex.Message}");
                }
            }

            return data;
        }

        /// <summary>データフォルダから読む。ファイルがなければその部分を空として扱う。</summary>
        public static DesktopAgentAppData Load(string dataFolder)
        {
            string settingsJson = ReadIfExists(dataFolder, DesktopAgentDataLayout.SettingsRelativePath, out string settingsProblem);
            string indexJson = ReadIfExists(dataFolder, DesktopAgentDataLayout.CharacterIndexRelativePath, out string indexProblem);
            var data = Parse(settingsJson, indexJson);
            if (settingsProblem != null) data.Problems.Add(settingsProblem);
            if (indexProblem != null) data.Problems.Add(indexProblem);
            return data;
        }

        /// <summary>役割（<see cref="RoleTts"/> / <see cref="RoleAgent"/>）のサービス。</summary>
        public List<DesktopAgentService> GetServices(string role)
        {
            return Services.FindAll(s => string.Equals(s.role, role, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>その役割の登録済みのサービス。なければ null。</summary>
        public DesktopAgentService FindService(string id, string role)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            string trimmed = id.Trim();
            return Services.Find(s => string.Equals(s.id, trimmed, StringComparison.OrdinalIgnoreCase)
                && string.Equals(s.role, role, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>読み込み済みのキャラクター。なければ null。</summary>
        public DesktopAgentCharacter FindCharacter(string characterUuid)
        {
            if (string.IsNullOrWhiteSpace(characterUuid)) return null;
            return Characters.Find(c => string.Equals(c.characterUuid, characterUuid.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        private static string ReadIfExists(string dataFolder, string relativePath, out string problem)
        {
            problem = null;
            if (string.IsNullOrEmpty(dataFolder)) return null;

            string path = Path.Combine(dataFolder, relativePath);
            if (!File.Exists(path)) return null;

            try
            {
                // アプリが書き込み中でも読めるようにする
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream))
                {
                    return reader.ReadToEnd();
                }
            }
            catch (Exception ex)
            {
                problem = $"{relativePath}: {ex.Message}";
                return null;
            }
        }
    }
}

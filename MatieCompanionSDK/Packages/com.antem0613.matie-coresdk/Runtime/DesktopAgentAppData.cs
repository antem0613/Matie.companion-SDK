using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// DesktopAgent のデータフォルダ（persistentDataPath）の決まりごと。SDK はここからアプリの設定ファイルと、
    /// 追加済みのキャラクターのフォルダ（<c>Characters/&lt;UUID&gt;/</c> のマニフェスト）を直接読む（DesktopAgent の spec/sdk.md §2.4、spec/data.md §3）。
    /// </summary>
    public static class DesktopAgentDataLayout
    {
        public const string SettingsRelativePath = "Settings/application_settings.json";
        /// <summary>追加した .cmpn を展開するフォルダ（その下に <c>&lt;UUID&gt;/character.manifest</c>）。</summary>
        public const string CharactersRelativePath = "Characters";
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

    /// <summary>アプリに読み込み済みのキャラクター（Characters/&lt;UUID&gt;/character.manifest のうち、SDK が使う項目）。</summary>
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

        public List<DesktopAgentService> Services { get; } = new List<DesktopAgentService>();
        public List<DesktopAgentCharacter> Characters { get; } = new List<DesktopAgentCharacter>();

        /// <summary>読み込みで起きた問題（読めなかったファイルなど）。空なら問題なし。</summary>
        public List<string> Problems { get; } = new List<string>();

        /// <summary>
        /// 設定ファイルの JSON と、キャラクターのマニフェストの JSON（キーは読んだ場所。問題の記録に使う）から作る。
        /// どちらも null・空でもよい（その部分を空として扱う）。壊れた JSON は <see cref="Problems"/> に記録して空として扱う。
        /// </summary>
        public static DesktopAgentAppData Parse(string settingsJson, IEnumerable<KeyValuePair<string, string>> manifestJsons = null)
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

            foreach (var pair in manifestJsons ?? Array.Empty<KeyValuePair<string, string>>())
            {
                if (!CharacterPackageArchive.TryParseManifest(pair.Value, out var manifest, out _))
                {
                    data.Problems.Add($"{pair.Key}: マニフェストを読めません");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(manifest.characterId)) continue;
                if (data.FindCharacter(manifest.characterId) != null) continue;

                data.Characters.Add(new DesktopAgentCharacter
                {
                    characterUuid = manifest.characterId.Trim(),
                    displayName = manifest.displayName ?? "",
                });
            }

            return data;
        }

        /// <summary>
        /// データフォルダから読む。設定ファイルと、<c>Characters/</c> の各フォルダ（. で始まる作業用のフォルダを除く）の
        /// マニフェストを読む。ないものは空として扱う。
        /// </summary>
        public static DesktopAgentAppData Load(string dataFolder)
        {
            string settingsJson = ReadIfExists(dataFolder, DesktopAgentDataLayout.SettingsRelativePath, out string settingsProblem);
            var problems = new List<string>();
            if (settingsProblem != null) problems.Add(settingsProblem);

            var manifests = new List<KeyValuePair<string, string>>();
            foreach (string relativePath in FindManifestPaths(dataFolder, problems))
            {
                string json = ReadIfExists(dataFolder, relativePath, out string problem);
                if (problem != null) problems.Add(problem);
                else if (json != null) manifests.Add(new KeyValuePair<string, string>(relativePath, json));
            }

            var data = Parse(settingsJson, manifests);
            data.Problems.AddRange(problems);
            return data;
        }

        /// <summary><c>Characters/&lt;フォルダ&gt;/character.manifest</c> の相対パス（フォルダ名の順）。</summary>
        private static List<string> FindManifestPaths(string dataFolder, List<string> problems)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(dataFolder)) return result;

            string root = Path.Combine(dataFolder, DesktopAgentDataLayout.CharactersRelativePath);
            if (!Directory.Exists(root)) return result;

            string[] folders;
            try
            {
                folders = Directory.GetDirectories(root);
            }
            catch (Exception ex)
            {
                problems.Add($"{DesktopAgentDataLayout.CharactersRelativePath}: {ex.Message}");
                return result;
            }

            Array.Sort(folders, StringComparer.OrdinalIgnoreCase);
            foreach (string folder in folders)
            {
                string name = Path.GetFileName(folder);
                if (name.StartsWith(".", StringComparison.Ordinal)) continue;
                if (!File.Exists(Path.Combine(folder, CharacterPackage.ManifestFileName))) continue;

                result.Add(Path.Combine(DesktopAgentDataLayout.CharactersRelativePath, name, CharacterPackage.ManifestFileName));
            }

            return result;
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

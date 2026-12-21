using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Antem0613.MatieCoreSDK
{
    /// <summary><see cref="CharacterPackageArchive.Inspect"/> の結果。</summary>
    public sealed class CharacterPackageInspection
    {
        /// <summary>読めたマニフェスト（読めなかったら null）。</summary>
        public CharacterPackageManifest Manifest;
        public readonly List<CharacterPackageIssue> Issues = new List<CharacterPackageIssue>();
        public bool Succeeded => Manifest != null && !CharacterPackageValidator.HasErrors(Issues);
    }

    /// <summary>
    /// .cmpn のコンテナ（zip）の書き出し・検証・展開（Matie の spec/sdk.md §4・§5）。
    /// ファイルの読み書きだけでメインスレッドを必要としないので、スレッドプールから呼んでよい。
    /// </summary>
    public static class CharacterPackageArchive
    {
        /// <summary>
        /// files（コンテナ内のパス → 元のファイル）を入れたコンテナを書き出す。manifest.files はハッシュを計算して置き換える。
        /// 書き出しは一時ファイルを経由し、失敗したときに途中のファイルを残さない。
        /// </summary>
        public static void Write(string outputPath, CharacterPackageManifest manifest, IReadOnlyList<KeyValuePair<string, string>> files)
        {
            if (manifest == null) throw new ArgumentNullException(nameof(manifest));
            if (files == null) throw new ArgumentNullException(nameof(files));

            manifest.files = new List<CharacterPackageFile>();
            foreach (var file in files)
            {
                if (!CharacterPackageValidator.IsSafeEntryPath(file.Key) || file.Key == CharacterPackage.ManifestFileName)
                {
                    throw new ArgumentException($"Invalid entry path: {file.Key}");
                }

                using (var stream = File.OpenRead(file.Value))
                {
                    manifest.files.Add(new CharacterPackageFile(file.Key, ComputeSha256(stream)));
                }
            }

            string tempPath = outputPath + ".tmp";
            try
            {
                using (var output = new FileStream(tempPath, FileMode.Create, FileAccess.Write))
                using (var zip = new ZipArchive(output, ZipArchiveMode.Create))
                {
                    var manifestEntry = zip.CreateEntry(CharacterPackage.ManifestFileName, System.IO.Compression.CompressionLevel.Optimal);
                    using (var writer = new StreamWriter(manifestEntry.Open(), new UTF8Encoding(false)))
                    {
                        writer.Write(JsonUtility.ToJson(manifest, true));
                    }

                    foreach (var file in files)
                    {
                        var entry = zip.CreateEntry(file.Key, System.IO.Compression.CompressionLevel.Optimal);
                        using (var source = File.OpenRead(file.Value))
                        using (var target = entry.Open())
                        {
                            source.CopyTo(target);
                        }
                    }
                }

                if (File.Exists(outputPath))
                {
                    File.Delete(outputPath);
                }

                File.Move(tempPath, outputPath);
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
        }

        /// <summary>
        /// パッケージを検証する。順番は spec/sdk.md §5 のとおり（マニフェスト → 互換 → ファイル一覧とハッシュ）で、
        /// エラーが出た段階で止める。host が null なら互換は判定しない（SDK が出力直後に確かめる場合）。
        /// </summary>
        public static CharacterPackageInspection Inspect(string packagePath, CharacterPackageHost host)
        {
            var result = new CharacterPackageInspection();
            if (!string.Equals(Path.GetExtension(packagePath), CharacterPackage.FileExtension, StringComparison.OrdinalIgnoreCase))
            {
                result.Issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.PackageInvalidExtension, Path.GetFileName(packagePath)));
                return result;
            }

            try
            {
                using (var zip = ZipFile.OpenRead(packagePath))
                {
                    var manifestEntry = zip.GetEntry(CharacterPackage.ManifestFileName);
                    if (manifestEntry == null)
                    {
                        result.Issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.PackageNotSingleFile, CharacterPackage.ManifestFileName));
                        return result;
                    }

                    string json;
                    using (var reader = new StreamReader(manifestEntry.Open(), Encoding.UTF8))
                    {
                        json = reader.ReadToEnd();
                    }

                    if (!TryParseManifest(json, out var manifest, out bool capabilitiesPresent))
                    {
                        result.Issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.ManifestUnreadable, CharacterPackage.ManifestFileName));
                        return result;
                    }

                    result.Manifest = manifest;
                    CharacterPackageValidator.ValidateManifest(manifest, capabilitiesPresent, result.Issues);
                    if (CharacterPackageValidator.HasErrors(result.Issues)) return result;

                    if (host != null)
                    {
                        CharacterPackageValidator.CheckCompatibility(manifest, host, result.Issues);
                        if (CharacterPackageValidator.HasErrors(result.Issues)) return result;
                    }

                    var actual = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var entry in zip.Entries)
                    {
                        // フォルダのエントリ（名前が / で終わる）とマニフェスト自身は一覧の対象外
                        if (entry.FullName.EndsWith("/", StringComparison.Ordinal) || entry.FullName == CharacterPackage.ManifestFileName)
                        {
                            continue;
                        }

                        actual.Add(entry.FullName);
                    }

                    CharacterPackageValidator.VerifyFiles(manifest, actual, result.Issues);
                    if (!manifest.files.Exists(f => f != null && f.path == CharacterPackage.BundleFileName))
                    {
                        result.Issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.PackageMissingFile, CharacterPackage.BundleFileName));
                    }
                }
            }
            catch (InvalidDataException ex)
            {
                // zip として読めない
                result.Issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.PackageNotSingleFile, ex.Message));
            }

            return result;
        }

        /// <summary>
        /// 検証済みのパッケージの、マニフェストと一覧のファイルを destinationDirectory に展開する（既存のファイルは上書き）。
        /// </summary>
        public static void ExtractTo(string packagePath, CharacterPackageManifest manifest, string destinationDirectory)
        {
            Directory.CreateDirectory(destinationDirectory);
            using (var zip = ZipFile.OpenRead(packagePath))
            {
                ExtractEntry(zip, CharacterPackage.ManifestFileName, destinationDirectory);
                foreach (var file in manifest.files)
                {
                    if (!CharacterPackageValidator.IsSafeEntryPath(file.path))
                    {
                        throw new InvalidDataException($"Invalid entry path: {file.path}");
                    }

                    ExtractEntry(zip, file.path, destinationDirectory);
                }
            }
        }

        /// <summary>マニフェストの JSON を読む。capabilitiesPresent は capabilities の項目があったか。</summary>
        public static bool TryParseManifest(string json, out CharacterPackageManifest manifest, out bool capabilitiesPresent)
        {
            manifest = null;
            capabilitiesPresent = false;
            if (string.IsNullOrWhiteSpace(json))
            {
                return false;
            }

            try
            {
                manifest = JsonUtility.FromJson<CharacterPackageManifest>(json);
                // 前の名前の項目（desktopAgentCompatibility）は、matieCompatibility がなければ読む
                if (manifest != null && string.IsNullOrWhiteSpace(manifest.matieCompatibility))
                {
                    var legacy = JsonUtility.FromJson<CharacterPackageManifest.LegacyFields>(json);
                    if (legacy != null && !string.IsNullOrWhiteSpace(legacy.desktopAgentCompatibility))
                    {
                        manifest.matieCompatibility = legacy.desktopAgentCompatibility;
                    }
                }
            }
            catch (ArgumentException)
            {
                return false;
            }

            capabilitiesPresent = json.Contains("\"capabilities\"");
            return manifest != null;
        }

        /// <summary>SHA-256 を 16 進の小文字で返す。</summary>
        public static string ComputeSha256(Stream stream)
        {
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                var builder = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash)
                {
                    builder.Append(b.ToString("x2"));
                }

                return builder.ToString();
            }
        }

        private static void ExtractEntry(ZipArchive zip, string entryPath, string destinationDirectory)
        {
            var entry = zip.GetEntry(entryPath) ?? throw new FileNotFoundException($"Entry not found: {entryPath}");
            string target = Path.Combine(destinationDirectory, entryPath.Replace('/', Path.DirectorySeparatorChar));
            string directory = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            using (var source = entry.Open())
            using (var output = new FileStream(target, FileMode.Create, FileAccess.Write))
            {
                source.CopyTo(output);
            }
        }
    }
}

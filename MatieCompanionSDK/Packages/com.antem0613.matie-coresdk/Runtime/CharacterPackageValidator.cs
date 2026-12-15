using System;
using System.Collections.Generic;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// パッケージの検証のエラー・警告のコード（DesktopAgent の spec/sdk.md §3）。
    /// </summary>
    public static class CharacterPackageErrorCodes
    {
        public const string ManifestMissingField = "SDK-MANIFEST-001";
        public const string ManifestInvalidSemver = "SDK-MANIFEST-002";
        public const string ManifestUnreadable = "SDK-MANIFEST-003";
        public const string ManifestInvalidValue = "SDK-MANIFEST-004";

        public const string PackageNotSingleFile = "SDK-PACKAGE-001";
        public const string PackageInvalidExtension = "SDK-PACKAGE-002";
        public const string PackageUnlistedFile = "SDK-PACKAGE-003";
        public const string PackageMissingFile = "SDK-PACKAGE-004";
        public const string PackageHashMismatch = "SDK-PACKAGE-005";

        public const string CharNoCompanionData = "SDK-CHAR-001";
        public const string CharNoAnimator = "SDK-CHAR-002";
        public const string CharInvalidPivot = "SDK-CHAR-004";
        public const string CharHierarchyNotPreserved = "SDK-CHAR-005";
        /// <summary>設定のコンポーネントを取り除いたあとに、アプリにないスクリプトが残っている（エクスポート時）</summary>
        public const string CharUnsupportedScript = "SDK-CHAR-006";
        /// <summary>設定が、キャラクターの外のオブジェクトを指している（エクスポート時）</summary>
        public const string CharReferenceOutside = "SDK-CHAR-007";

        public const string AssetEntryNotFound = "SDK-ASSET-001";
        public const string AssetUnsupportedShader = "SDK-ASSET-002";

        public const string CompatDesktopAgent = "SDK-COMPAT-001";
        public const string CompatUnity = "SDK-COMPAT-002";
        public const string CompatCoreSdk = "SDK-COMPAT-003";
        public const string CompatDefaultController = "SDK-COMPAT-004";

        public const string WarnTtsUnset = "SDK-WARN-001";
        public const string WarnNoPortrait = "SDK-WARN-002";
        public const string WarnNoCallName = "SDK-WARN-003";
        public const string WarnNoPersonality = "SDK-WARN-004";
        public const string WarnAgentUnset = "SDK-WARN-005";

        // アニメーション（エクスポート時のマージ。spec/sdk.md §2.5）
        public const string AnimReservedParameterType = "SDK-ANIM-001";
        public const string AnimUnsupportedBehaviour = "SDK-ANIM-002";
        public const string AnimOverrideController = "SDK-ANIM-003";

        public const string WarnAnyStateRemoved = "SDK-WARN-006";
        public const string WarnTransitionDropped = "SDK-WARN-007";
        public const string WarnWalkTagReplaced = "SDK-WARN-008";
        public const string WarnDefaultClipMissing = "SDK-WARN-009";
        public const string WarnGenericStateNoMotion = "SDK-WARN-010";
        public const string WarnExpressionMovesBones = "SDK-WARN-011";
        public const string WarnAnimatorControllerReplaced = "SDK-WARN-012";
        public const string WarnParameterTypeConflict = "SDK-WARN-013";
        public const string WarnEmptyController = "SDK-WARN-014";
        public const string WarnLayerDeadEnd = "SDK-WARN-015";

        public const string WarnNoGreetings = "SDK-WARN-016";
        /// <summary>設定が指すオブジェクトを、パスで一意に表せない（同じ名前の兄弟がある。アプリでは別のものを指しうる）</summary>
        public const string WarnAmbiguousObjectPath = "SDK-WARN-017";
        /// <summary>同じ側（左・右）の吹き出しの基準点が複数ある（ヒエラルキーで最初のものを使う）</summary>
        public const string WarnMultipleSpeechBubbleAnchors = "SDK-WARN-018";
        /// <summary>揺れモノの関節が親子でつながっていない（次の関節が前の関節の子でない。その区間は回っても先が付いてこない）</summary>
        public const string WarnSpringJointNotChild = "SDK-WARN-019";
        /// <summary>揺れモノの関節が 2 つ未満（先端しかないので揺れない）</summary>
        public const string WarnSpringTooShort = "SDK-WARN-020";
        /// <summary>状態に置いたエフェクトの指定が、キャラクターの中に見つからない（その指定は何もしない）</summary>
        public const string WarnEffectNotFound = "SDK-WARN-021";
        /// <summary>エフェクトが最初から再生される（アクティブで、Play On Awake の ParticleSystem がある）</summary>
        public const string WarnEffectPlaysOnAwake = "SDK-WARN-022";
        /// <summary>表情・口の形のシェイプキーが見つからない（メッシュにその名前のシェイプキーがない。その指定は使わない）</summary>
        public const string WarnBlendShapeNotFound = "SDK-WARN-023";
        /// <summary>表情とリップシンクの設定（CompanionFace）が複数ある（ヒエラルキーで最初のものを使う）</summary>
        public const string WarnMultipleFaces = "SDK-WARN-024";
    }

    /// <summary>検証で見つかった問題 1 件。</summary>
    [Serializable]
    public class CharacterPackageIssue
    {
        public string code = "";
        /// <summary>補足（項目名・ファイル名・版など。利用者向けの文章はコードから各自で作る）。</summary>
        public string detail = "";
        public bool isError = true;

        public CharacterPackageIssue()
        {
        }

        public CharacterPackageIssue(string code, string detail, bool isError = true)
        {
            this.code = code;
            this.detail = detail ?? "";
            this.isError = isError;
        }

        public override string ToString() => string.IsNullOrEmpty(detail) ? code : $"{code}: {detail}";
    }

    /// <summary>
    /// 読み込む側（アプリ）の環境。互換の判定に使う。
    /// </summary>
    public class CharacterPackageHost
    {
        /// <summary>DesktopAgent の版（semver。Application.version）。</summary>
        public string DesktopAgentVersion = "";
        /// <summary>アプリの Unity の版（Application.unityVersion）。</summary>
        public string UnityVersion = "";
        public string BuildTarget = CharacterPackage.BuildTarget;
        public string CoreSdkVersion = CoreSdkInfo.Version;
        public string DefaultControllerVersion = CharacterPackage.DefaultControllerVersion;
    }

    /// <summary>
    /// マニフェスト・互換・ファイル一覧の検証（DesktopAgent の spec/sdk.md §3・§5）。バンドルの中身は見ない。
    /// </summary>
    public static class CharacterPackageValidator
    {
        /// <summary>マニフェストの必須項目と値の形式を検証する。capabilitiesPresent は JSON に capabilities があったか（bool は欠落を区別できないため）。</summary>
        public static void ValidateManifest(CharacterPackageManifest manifest, bool capabilitiesPresent, List<CharacterPackageIssue> issues)
        {
            if (manifest == null)
            {
                issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.ManifestUnreadable, CharacterPackage.ManifestFileName));
                return;
            }

            RequireField(manifest.sdkPackageId, "sdkPackageId", issues);
            RequireField(manifest.sdkPackageVersion, "sdkPackageVersion", issues);
            RequireField(manifest.desktopAgentCompatibility, "desktopAgentCompatibility", issues);
            RequireField(manifest.characterId, "characterId", issues);
            RequireField(manifest.displayName, "displayName", issues);
            RequireField(manifest.model?.entry, "model.entry", issues);
            if (!capabilitiesPresent || manifest.capabilities == null)
            {
                issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.ManifestMissingField, "capabilities"));
            }

            RequireField(manifest.rigType, "rigType", issues);
            RequireField(manifest.unityVersion, "unityVersion", issues);
            RequireField(manifest.buildTarget, "buildTarget", issues);
            RequireField(manifest.coreSdkVersion, "coreSdkVersion", issues);
            RequireField(manifest.defaultControllerVersion, "defaultControllerVersion", issues);
            if (manifest.files == null || manifest.files.Count == 0)
            {
                issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.ManifestMissingField, "files"));
            }

            RequireSemver(manifest.sdkPackageVersion, "sdkPackageVersion", issues);
            RequireSemver(manifest.coreSdkVersion, "coreSdkVersion", issues);
            if (!string.IsNullOrWhiteSpace(manifest.desktopAgentCompatibility) && !VersionRange.IsValid(manifest.desktopAgentCompatibility))
            {
                issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.ManifestInvalidSemver, $"desktopAgentCompatibility={manifest.desktopAgentCompatibility}"));
            }

            if (!string.IsNullOrWhiteSpace(manifest.characterId) && !Guid.TryParseExact(manifest.characterId, "D", out _))
            {
                issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.ManifestInvalidValue, $"characterId={manifest.characterId}"));
            }

            if (!string.IsNullOrWhiteSpace(manifest.rigType)
                && manifest.rigType != CharacterPackage.RigHumanoid
                && manifest.rigType != CharacterPackage.RigGeneric)
            {
                issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.ManifestInvalidValue, $"rigType={manifest.rigType}"));
            }

            if (manifest.files != null)
            {
                foreach (var file in manifest.files)
                {
                    if (file == null || !IsSafeEntryPath(file.path) || string.IsNullOrWhiteSpace(file.sha256))
                    {
                        issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.ManifestInvalidValue, $"files[].path={file?.path}"));
                    }
                }
            }
        }

        /// <summary>アプリとの互換を判定する（SDK-COMPAT-*）。</summary>
        public static void CheckCompatibility(CharacterPackageManifest manifest, CharacterPackageHost host, List<CharacterPackageIssue> issues)
        {
            if (manifest == null || host == null)
            {
                return;
            }

            if (!VersionRange.Satisfies(manifest.desktopAgentCompatibility, host.DesktopAgentVersion))
            {
                issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.CompatDesktopAgent,
                    $"{manifest.desktopAgentCompatibility} / DesktopAgent {host.DesktopAgentVersion}"));
            }

            if (!IsUnityCompatible(manifest.unityVersion, host.UnityVersion)
                || !string.Equals(manifest.buildTarget, host.BuildTarget, StringComparison.Ordinal))
            {
                issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.CompatUnity,
                    $"{manifest.unityVersion} {manifest.buildTarget} / {host.UnityVersion} {host.BuildTarget}"));
            }

            if (!IsCoreSdkCompatible(manifest.coreSdkVersion, host.CoreSdkVersion))
            {
                issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.CompatCoreSdk,
                    $"{manifest.coreSdkVersion} / {host.CoreSdkVersion}"));
            }

            if (!string.Equals(manifest.defaultControllerVersion, host.DefaultControllerVersion, StringComparison.Ordinal))
            {
                issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.CompatDefaultController,
                    $"{manifest.defaultControllerVersion} / {host.DefaultControllerVersion}"));
            }
        }

        /// <summary>
        /// コンテナの実際のファイル（パス → SHA-256）とマニフェストの一覧を突き合わせる（SDK-PACKAGE-003〜005）。
        /// actualHashes にマニフェスト自身は含めない。
        /// </summary>
        public static void VerifyFiles(CharacterPackageManifest manifest, IReadOnlyDictionary<string, string> actualHashes, List<CharacterPackageIssue> issues)
        {
            var listed = new HashSet<string>(StringComparer.Ordinal);
            if (manifest?.files != null)
            {
                foreach (var file in manifest.files)
                {
                    if (file == null || string.IsNullOrEmpty(file.path))
                    {
                        continue;
                    }

                    listed.Add(file.path);
                    if (!actualHashes.TryGetValue(file.path, out string actual))
                    {
                        issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.PackageMissingFile, file.path));
                    } else if (!string.Equals(actual, file.sha256, StringComparison.OrdinalIgnoreCase))
                    {
                        issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.PackageHashMismatch, file.path));
                    }
                }
            }

            foreach (var path in actualHashes.Keys)
            {
                if (!listed.Contains(path))
                {
                    issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.PackageUnlistedFile, path));
                }
            }
        }

        /// <summary>Unity の版の互換: メジャー・マイナー（例: 6000.5）が同じなら互換とする。</summary>
        public static bool IsUnityCompatible(string packageUnityVersion, string hostUnityVersion)
        {
            string a = UnityStream(packageUnityVersion);
            return a != null && a == UnityStream(hostUnityVersion);
        }

        /// <summary>
        /// MatieCoreSDK の版の互換: メジャーが同じで、パッケージのマイナーがアプリ以下（0.x の間はマイナーも同じ）。パッチは問わない。
        /// </summary>
        public static bool IsCoreSdkCompatible(string packageCoreSdkVersion, string hostCoreSdkVersion)
        {
            if (!SemanticVersion.TryParse(packageCoreSdkVersion, out var package) || !SemanticVersion.TryParse(hostCoreSdkVersion, out var host))
            {
                return false;
            }

            if (package.Major != host.Major)
            {
                return false;
            }

            return host.Major == 0 ? package.Minor == host.Minor : package.Minor <= host.Minor;
        }

        /// <summary>コンテナ内のパスとして安全か（相対パスで、上の階層・ドライブを指さない。区切りは /）。</summary>
        public static bool IsSafeEntryPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.IndexOf('\\') >= 0 || path.IndexOf(':') >= 0 || path.StartsWith("/", StringComparison.Ordinal))
            {
                return false;
            }

            foreach (string segment in path.Split('/'))
            {
                if (segment.Length == 0 || segment == "." || segment == "..")
                {
                    return false;
                }
            }

            return true;
        }

        public static bool HasErrors(List<CharacterPackageIssue> issues)
        {
            foreach (var issue in issues)
            {
                if (issue.isError) return true;
            }

            return false;
        }

        private static string UnityStream(string unityVersion)
        {
            if (string.IsNullOrWhiteSpace(unityVersion))
            {
                return null;
            }

            string[] parts = unityVersion.Trim().Split('.');
            return parts.Length >= 2 && parts[0].Length > 0 && parts[1].Length > 0 ? parts[0] + "." + parts[1] : null;
        }

        private static void RequireField(string value, string name, List<CharacterPackageIssue> issues)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.ManifestMissingField, name));
            }
        }

        private static void RequireSemver(string value, string name, List<CharacterPackageIssue> issues)
        {
            if (!string.IsNullOrWhiteSpace(value) && !SemanticVersion.TryParse(value, out _))
            {
                issues.Add(new CharacterPackageIssue(CharacterPackageErrorCodes.ManifestInvalidSemver, $"{name}={value}"));
            }
        }
    }
}

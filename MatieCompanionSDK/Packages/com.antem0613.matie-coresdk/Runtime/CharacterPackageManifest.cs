using System;
using System.Collections.Generic;

namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// .cmpn の中のマニフェスト（character.manifest。JSON）。項目は Matie の spec/sdk.md §2.3。JsonUtility 互換。
    /// </summary>
    [Serializable]
    public class CharacterPackageManifest
    {
        public const string CurrentManifestVersion = "1.0";

        /// <summary>前の名前の項目（読むときだけ使う。アプリの名前を Matie にする前の .cmpn のため）。</summary>
        [Serializable]
        public class LegacyFields
        {
            public string desktopAgentCompatibility = "";
        }

        /// <summary>マニフェストの形式の版。</summary>
        public string manifestVersion = CurrentManifestVersion;

        /// <summary>出力した SDK のパッケージ名（逆ドメイン形式。例: com.antem0613.matie-companionsdk）。</summary>
        public string sdkPackageId = "";
        /// <summary>出力した SDK の版（semver）。</summary>
        public string sdkPackageVersion = "";
        /// <summary>読み込める Matie の版の範囲（<see cref="VersionRange"/>）。</summary>
        public string matieCompatibility = "";

        /// <summary>キャラクターの UUID（SDK が初回のエクスポートで生成する）。</summary>
        public string characterId = "";
        public string displayName = "";

        public CharacterPackageModel model = new CharacterPackageModel();
        public CharacterPackageCapabilities capabilities = new CharacterPackageCapabilities();

        /// <summary><see cref="CharacterPackage.RigHumanoid"/> / <see cref="CharacterPackage.RigGeneric"/>。</summary>
        public string rigType = "";
        /// <summary>AssetBundle をビルドした Unity の版（例: 6000.5.9f1）。</summary>
        public string unityVersion = "";
        /// <summary>AssetBundle のビルド対象（例: StandaloneWindows64）。</summary>
        public string buildTarget = "";
        /// <summary>エクスポートに使った MatieCoreSDK の版。</summary>
        public string coreSdkVersion = "";
        /// <summary>マージに使った既定のコントローラーの版。</summary>
        public string defaultControllerVersion = "";

        /// <summary>コンテナ内のファイル（マニフェスト自身を除く）。</summary>
        public List<CharacterPackageFile> files = new List<CharacterPackageFile>();

        // 任意
        public string defaultVoiceProfile = "";
        public List<string> tags = new List<string>();
    }

    [Serializable]
    public class CharacterPackageModel
    {
        /// <summary>AssetBundle 内のプレハブ名（拡張子なし）。</summary>
        public string entry = "";
    }

    [Serializable]
    public class CharacterPackageCapabilities
    {
        public bool desktopHabitat = true;
        public bool wallpaperHabitat = false;
        public bool voiceInteraction = true;
    }

    [Serializable]
    public class CharacterPackageFile
    {
        /// <summary>コンテナ内のパス（区切りは /）。</summary>
        public string path = "";
        /// <summary>SHA-256（16 進の小文字）。</summary>
        public string sha256 = "";

        public CharacterPackageFile()
        {
        }

        public CharacterPackageFile(string path, string sha256)
        {
            this.path = path;
            this.sha256 = sha256;
        }
    }
}

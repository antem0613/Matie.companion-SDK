namespace Antem0613.MatieCoreSDK
{
    /// <summary>
    /// MatieCoreSDK 自体の情報。<see cref="Version"/> は package.json の version と必ずそろえる（テストで確かめる）。
    /// アプリはこの値を自分の MatieCoreSDK の版として、パッケージの coreSdkVersion の互換を判定する。
    /// </summary>
    public static class CoreSdkInfo
    {
        public const string PackageName = "com.antem0613.matie-coresdk";
        public const string Version = "0.4.10";
    }

    /// <summary>
    /// キャラクターのパッケージ（.cmpn）の決まりごと（DesktopAgent の spec/sdk.md §2・§4）。
    /// SDK のエクスポーターとアプリの読み込みの両方が使う。
    /// </summary>
    public static class CharacterPackage
    {
        public const string FileExtension = ".cmpn";
        public const string ManifestFileName = "character.manifest";
        public const string BundleFileName = "character.bundle";
        public const string PortraitFileName = "portrait.png";

        /// <summary>バンドル内の companion_data（<see cref="CompanionCharacterData"/> の JSON）のアセット名。</summary>
        public const string CompanionDataAssetName = "companion_data";

        /// <summary>アプリが読み込めるビルド対象。</summary>
        public const string BuildTarget = "StandaloneWindows64";

        /// <summary>
        /// 既定のコントローラーの版。パッケージの値とアプリの値が違えば読み込まない（SDK-COMPAT-004。再エクスポートを促す）。
        /// 既定のコントローラーの構造（状態・パラメーター・トリガー）か既定の中身（CompanionDefaultMotions）を変えたら上げる。
        /// 1: 自作の既定の動き（KAWAII ANIMATIONS を使わない。2026-12-15）
        /// </summary>
        public const string DefaultControllerVersion = "1";

        /// <summary>この版の SDK が出力するパッケージを読み込める DesktopAgent の版の範囲（<see cref="VersionRange"/>）。</summary>
        public const string DesktopAgentCompatibility = ">=1.0.0 <2.0.0";

        /// <summary>既定のキャラクター（Judy。SDK からのエクスポートを必要としない）の予約の UUID。</summary>
        public const string ReservedDefaultCharacterId = "00000000-0000-0000-0000-000000000000";

        public const string RigHumanoid = "Humanoid";
        public const string RigGeneric = "Generic";
    }
}

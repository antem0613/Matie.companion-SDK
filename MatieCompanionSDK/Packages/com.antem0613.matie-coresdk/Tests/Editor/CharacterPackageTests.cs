using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using NUnit.Framework;
using UnityEngine;

namespace Antem0613.MatieCoreSDK.Editor.Tests
{
    class SemanticVersionTests
    {
        [TestCase("1.2.3", true)]
        [TestCase("0.0.0", true)]
        [TestCase("1.2.3-beta.1", true)]
        [TestCase("1.2.3+build", true)]
        [TestCase("1.2", false)]
        [TestCase("01.2.3", false)]
        [TestCase("1.2.x", false)]
        [TestCase("", false)]
        public void TryParse(string text, bool expected)
        {
            Assert.AreEqual(expected, SemanticVersion.TryParse(text, out _));
        }

        [Test]
        public void ReadsLegacyCompatibilityField()
        {
            // アプリの名前を Matie にする前の .cmpn（desktopAgentCompatibility）も読める
            Assert.IsTrue(CharacterPackageArchive.TryParseManifest(@"{""manifestVersion"":""1.0"",""desktopAgentCompatibility"":"">=1.0.0 <2.0.0""}", out var legacy, out _));
            Assert.AreEqual(">=1.0.0 <2.0.0", legacy.matieCompatibility);
            Assert.IsTrue(CharacterPackageArchive.TryParseManifest(@"{""matieCompatibility"":"">=1.2.0"",""desktopAgentCompatibility"":"">=1.0.0""}", out var both, out _));
            Assert.AreEqual(">=1.2.0", both.matieCompatibility, "新しい名前があればそちらを使う");
        }

        [Test]
        public void PrereleaseIsBeforeRelease()
        {
            SemanticVersion.TryParse("1.0.0-beta", out var pre);
            SemanticVersion.TryParse("1.0.0", out var release);
            Assert.Less(pre.CompareTo(release), 0);
        }

        [TestCase(">=1.0.0 <2.0.0", "1.0.0", true)]
        [TestCase(">=1.0.0 <2.0.0", "1.9.9", true)]
        [TestCase(">=1.0.0 <2.0.0", "2.0.0", false)]
        [TestCase(">=1.0.0 <2.0.0", "0.9.0", false)]
        [TestCase("1.2.3", "1.2.3", true)]
        [TestCase("=1.2.3", "1.2.4", false)]
        [TestCase(">1.0.0", "1.0.0", false)]
        [TestCase("<=1.0.0", "1.0.0", true)]
        [TestCase(">=x", "1.0.0", false)]
        [TestCase("", "1.0.0", false)]
        public void RangeSatisfies(string range, string version, bool expected)
        {
            Assert.AreEqual(expected, VersionRange.Satisfies(range, version));
        }
    }

    class CharacterPackageValidatorTests
    {
        internal static CharacterPackageManifest ValidManifest()
        {
            return new CharacterPackageManifest
            {
                sdkPackageId = "com.antem0613.matie-companionsdk",
                sdkPackageVersion = "0.2.0",
                matieCompatibility = CharacterPackage.MatieCompatibility,
                characterId = "3f2b6a1e-6a4c-4f0e-9a51-0d1b2c3d4e5f",
                displayName = "Test",
                model = new CharacterPackageModel { entry = "Test" },
                rigType = CharacterPackage.RigHumanoid,
                unityVersion = "6000.5.9f1",
                buildTarget = CharacterPackage.BuildTarget,
                coreSdkVersion = CoreSdkInfo.Version,
                defaultControllerVersion = CharacterPackage.DefaultControllerVersion,
                files = new List<CharacterPackageFile> { new CharacterPackageFile(CharacterPackage.BundleFileName, "00") },
            };
        }

        static CharacterPackageHost Host() => new CharacterPackageHost { MatieVersion = "1.0.0", UnityVersion = "6000.5.12f1" };

        static List<string> Codes(List<CharacterPackageIssue> issues) => issues.ConvertAll(i => i.code);

        [Test]
        public void ValidManifestHasNoIssues()
        {
            var issues = new List<CharacterPackageIssue>();
            CharacterPackageValidator.ValidateManifest(ValidManifest(), true, issues);
            CharacterPackageValidator.CheckCompatibility(ValidManifest(), Host(), issues);
            CollectionAssert.IsEmpty(issues);
        }

        [Test]
        public void MissingFieldsAreReported()
        {
            var manifest = ValidManifest();
            manifest.displayName = "";
            manifest.model.entry = "";
            manifest.files.Clear();
            var issues = new List<CharacterPackageIssue>();
            CharacterPackageValidator.ValidateManifest(manifest, false, issues);

            var details = issues.FindAll(i => i.code == CharacterPackageErrorCodes.ManifestMissingField).ConvertAll(i => i.detail);
            CollectionAssert.AreEquivalent(new[] { "displayName", "model.entry", "capabilities", "files" }, details);
        }

        [Test]
        public void InvalidValuesAreReported()
        {
            var manifest = ValidManifest();
            manifest.sdkPackageVersion = "1.0";
            manifest.characterId = "not-a-uuid";
            manifest.rigType = "Biped";
            manifest.files[0].path = "../evil.dll";
            var issues = new List<CharacterPackageIssue>();
            CharacterPackageValidator.ValidateManifest(manifest, true, issues);

            CollectionAssert.AreEquivalent(new[]
            {
                CharacterPackageErrorCodes.ManifestInvalidSemver,
                CharacterPackageErrorCodes.ManifestInvalidValue,
                CharacterPackageErrorCodes.ManifestInvalidValue,
                CharacterPackageErrorCodes.ManifestInvalidValue,
            }, Codes(issues));
        }

        [Test]
        public void IncompatiblePackagesAreReported()
        {
            var manifest = ValidManifest();
            manifest.matieCompatibility = ">=2.0.0";
            manifest.unityVersion = "6000.4.1f1";
            manifest.coreSdkVersion = "0.2.0";
            manifest.defaultControllerVersion = "0"; //版 1 より前の既定のコントローラーで書き出したもの
            var issues = new List<CharacterPackageIssue>();
            CharacterPackageValidator.CheckCompatibility(manifest, Host(), issues);

            CollectionAssert.AreEqual(new[]
            {
                CharacterPackageErrorCodes.CompatMatie,
                CharacterPackageErrorCodes.CompatUnity,
                CharacterPackageErrorCodes.CompatCoreSdk,
                CharacterPackageErrorCodes.CompatDefaultController,
            }, Codes(issues));
        }

        [Test]
        public void OtherBuildTargetIsIncompatible()
        {
            var manifest = ValidManifest();
            manifest.buildTarget = "StandaloneOSX";
            var issues = new List<CharacterPackageIssue>();
            CharacterPackageValidator.CheckCompatibility(manifest, Host(), issues);
            CollectionAssert.AreEqual(new[] { CharacterPackageErrorCodes.CompatUnity }, Codes(issues));
        }

        [TestCase("6000.5.9f1", "6000.5.12f1", true)]
        [TestCase("6000.5.9f1", "6000.6.0f1", false)]
        [TestCase("6000.5.9f1", "6001.5.9f1", false)]
        [TestCase("", "6000.5.9f1", false)]
        public void UnityCompatibility(string package, string host, bool expected)
        {
            Assert.AreEqual(expected, CharacterPackageValidator.IsUnityCompatible(package, host));
        }

        [TestCase("0.3.0", "0.3.5", true)]
        [TestCase("0.3.9", "0.3.0", true)]
        [TestCase("0.2.0", "0.3.0", false)]
        [TestCase("0.4.0", "0.3.0", false)]
        [TestCase("1.2.0", "1.3.0", true)]
        [TestCase("1.4.0", "1.3.0", false)]
        [TestCase("2.0.0", "1.3.0", false)]
        public void CoreSdkCompatibility(string package, string host, bool expected)
        {
            Assert.AreEqual(expected, CharacterPackageValidator.IsCoreSdkCompatible(package, host));
        }

        [TestCase("character.bundle", true)]
        [TestCase("sub/portrait.png", true)]
        [TestCase("../x", false)]
        [TestCase("a/../../x", false)]
        [TestCase("/abs", false)]
        [TestCase("C:/x", false)]
        [TestCase("a\\b", false)]
        [TestCase("a//b", false)]
        public void SafeEntryPath(string path, bool expected)
        {
            Assert.AreEqual(expected, CharacterPackageValidator.IsSafeEntryPath(path));
        }

        [Test]
        public void VerifyFilesReportsOnlyMissingFiles()
        {
            var manifest = ValidManifest();
            manifest.files = new List<CharacterPackageFile>
            {
                new CharacterPackageFile("a", "11"),
                new CharacterPackageFile("b", "22"),
                new CharacterPackageFile("c", "33"),
            };
            // b は中身が変わり、d は一覧にない。どちらも書き換えの検出をやめたのでエラーにしない
            var actual = new HashSet<string> { "a", "b", "d" };
            var issues = new List<CharacterPackageIssue>();
            CharacterPackageValidator.VerifyFiles(manifest, actual, issues);

            CollectionAssert.AreEquivalent(new[] { CharacterPackageErrorCodes.PackageMissingFile }, Codes(issues));
            Assert.AreEqual("c", issues[0].detail);
        }
    }

    class CharacterPackageArchiveTests
    {
        string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "CharacterPackageArchiveTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_dir, true); } catch (IOException) { }
        }

        string WritePackage(out CharacterPackageManifest manifest)
        {
            string bundle = Path.Combine(_dir, "src.bundle");
            string portrait = Path.Combine(_dir, "src.png");
            File.WriteAllBytes(bundle, new byte[] { 1, 2, 3, 4 });
            File.WriteAllBytes(portrait, new byte[] { 5, 6 });

            manifest = CharacterPackageValidatorTests.ValidManifest();
            string package = Path.Combine(_dir, "test" + CharacterPackage.FileExtension);
            CharacterPackageArchive.Write(package, manifest, new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>(CharacterPackage.BundleFileName, bundle),
                new KeyValuePair<string, string>(CharacterPackage.PortraitFileName, portrait),
            });
            return package;
        }

        static CharacterPackageHost Host() => new CharacterPackageHost { MatieVersion = "1.0.0", UnityVersion = "6000.5.9f1" };

        [Test]
        public void WrittenPackagePassesInspectionAndExtracts()
        {
            string package = WritePackage(out _);
            var inspection = CharacterPackageArchive.Inspect(package, Host());
            Assert.IsTrue(inspection.Succeeded, string.Join(", ", inspection.Issues));
            Assert.AreEqual(2, inspection.Manifest.files.Count);

            string target = Path.Combine(_dir, "out");
            CharacterPackageArchive.ExtractTo(package, inspection.Manifest, target);
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, File.ReadAllBytes(Path.Combine(target, CharacterPackage.BundleFileName)));
            Assert.IsTrue(File.Exists(Path.Combine(target, CharacterPackage.ManifestFileName)));
        }

        [Test]
        public void ModifiedFileIsAccepted()
        {
            string package = WritePackage(out _);
            using (var zip = ZipFile.Open(package, ZipArchiveMode.Update))
            {
                zip.GetEntry(CharacterPackage.BundleFileName).Delete();
                using (var stream = zip.CreateEntry(CharacterPackage.BundleFileName).Open())
                {
                    stream.Write(new byte[] { 9, 9 }, 0, 2);
                }

                using (var stream = zip.CreateEntry("extra.dll").Open())
                {
                    stream.WriteByte(0);
                }
            }

            // 書き換えの検出はしない（中身が変わっても、一覧にないファイルがあっても取り込む）
            var inspection = CharacterPackageArchive.Inspect(package, Host());
            Assert.IsTrue(inspection.Succeeded, string.Join(", ", inspection.Issues));
        }

        [Test]
        public void IncompatibleUnityIsRejectedBeforeFileCheck()
        {
            string package = WritePackage(out _);
            var host = Host();
            host.UnityVersion = "6000.6.0f1";
            var inspection = CharacterPackageArchive.Inspect(package, host);
            CollectionAssert.AreEqual(new[] { CharacterPackageErrorCodes.CompatUnity }, inspection.Issues.ConvertAll(i => i.code));
        }

        [Test]
        public void WrongExtensionAndNonZipAreRejected()
        {
            string text = Path.Combine(_dir, "x.zip");
            File.WriteAllText(text, "x");
            Assert.AreEqual(CharacterPackageErrorCodes.PackageInvalidExtension, CharacterPackageArchive.Inspect(text, Host()).Issues[0].code);

            string notZip = Path.Combine(_dir, "x" + CharacterPackage.FileExtension);
            File.WriteAllText(notZip, "not a zip");
            Assert.AreEqual(CharacterPackageErrorCodes.PackageNotSingleFile, CharacterPackageArchive.Inspect(notZip, Host()).Issues[0].code);
        }
    }

    class CoreSdkInfoTests
    {
        [Serializable]
        class PackageJson
        {
            public string name = "";
            public string version = "";
        }

        [Test]
        public void VersionMatchesPackageJson()
        {
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(CoreSdkInfo).Assembly);
            Assert.IsNotNull(info, "MatieCoreSDK package not found");
            var json = JsonUtility.FromJson<PackageJson>(File.ReadAllText(Path.Combine(info.resolvedPath, "package.json")));
            Assert.AreEqual(CoreSdkInfo.PackageName, json.name);
            Assert.AreEqual(CoreSdkInfo.Version, json.version);
        }
    }
}

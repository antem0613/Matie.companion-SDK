using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;

namespace Antem0613.MatieCoreSDK.Editor.Tests
{
    class DesktopAgentAppDataTests
    {
        private const string SettingsJson = @"{
  ""schemaVersion"": 4,
  ""character"": { ""scale"": 1.0 },
  ""services"": [
    { ""id"": ""stt-server"", ""displayName"": ""SttServer"", ""role"": ""STT"", ""path"": ""x"" },
    { ""id"": ""coeiroink"", ""displayName"": ""Coeiroink"", ""role"": ""TTS"" },
    { ""id"": ""voicevox"", ""displayName"": """", ""role"": ""TTS"" },
    { ""id"": ""backend-server"", ""displayName"": ""BackendServer"", ""role"": ""AGENT"" },
    { ""id"": """", ""displayName"": ""broken"", ""role"": ""TTS"" }
  ],
  ""characterServices"": { ""defaultTtsServiceId"": ""coeiroink"" }
}";

        private const string LuxManifest = @"{ ""manifestVersion"": ""1.0"", ""characterId"": ""371a713e-e6fd-49df-be93-bfb499b6cfd6"", ""displayName"": ""Lux"" }";
        private const string NoIdManifest = @"{ ""manifestVersion"": ""1.0"", ""characterId"": """", ""displayName"": ""Old"" }";

        private static List<KeyValuePair<string, string>> Manifests(params string[] jsons)
        {
            var result = new List<KeyValuePair<string, string>>();
            for (int i = 0; i < jsons.Length; i++) result.Add(new KeyValuePair<string, string>("m" + i, jsons[i]));
            return result;
        }

        [Test]
        public void ParseReadsServicesByRole()
        {
            var data = DesktopAgentAppData.Parse(SettingsJson, Manifests(LuxManifest));

            Assert.IsEmpty(data.Problems);
            CollectionAssert.AreEqual(new[] { "coeiroink", "voicevox" },
                data.GetServices(DesktopAgentAppData.RoleTts).ConvertAll(s => s.id));
            CollectionAssert.AreEqual(new[] { "backend-server" },
                data.GetServices(DesktopAgentAppData.RoleAgent).ConvertAll(s => s.id));
        }

        [Test]
        public void FindServiceChecksRole()
        {
            var data = DesktopAgentAppData.Parse(SettingsJson, null);

            Assert.IsNotNull(data.FindService(" Coeiroink ", DesktopAgentAppData.RoleTts));
            Assert.IsNull(data.FindService("coeiroink", DesktopAgentAppData.RoleAgent));
            Assert.IsNull(data.FindService("missing", DesktopAgentAppData.RoleTts));
            Assert.IsNull(data.FindService("", DesktopAgentAppData.RoleTts));
        }

        [Test]
        public void LabelFallsBackToId()
        {
            var data = DesktopAgentAppData.Parse(SettingsJson, null);

            Assert.AreEqual("Coeiroink (coeiroink)", data.FindService("coeiroink", DesktopAgentAppData.RoleTts).Label);
            Assert.AreEqual("voicevox", data.FindService("voicevox", DesktopAgentAppData.RoleTts).Label);
        }

        [Test]
        public void ParseReadsCharactersWithUuidOnly()
        {
            var data = DesktopAgentAppData.Parse(null, Manifests(LuxManifest, NoIdManifest, LuxManifest));

            Assert.AreEqual(1, data.Characters.Count);
            Assert.AreEqual("Lux", data.FindCharacter("371A713E-E6FD-49DF-BE93-BFB499B6CFD6").displayName);
            Assert.IsNull(data.FindCharacter("00000000-0000-0000-0000-000000000001"));
        }

        [Test]
        public void BrokenJsonIsReportedAndTreatedAsEmpty()
        {
            var data = DesktopAgentAppData.Parse("{ not json", Manifests("{ \"characterId\": ["));

            Assert.IsEmpty(data.Services);
            Assert.IsEmpty(data.Characters);
            Assert.AreEqual(2, data.Problems.Count);
        }

        [Test]
        public void FindDataFolderPicksFolderWithSettings()
        {
            string localLow = Path.Combine(Path.GetTempPath(), "MatieAppDataTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                Assert.IsNull(DesktopAgentDataLayout.FindDataFolder(localLow));

                string folder = Path.Combine(localLow, DesktopAgentDataLayout.CompanyFolderNames[1], DesktopAgentDataLayout.ProductFolderName);
                string settingsPath = Path.Combine(folder, DesktopAgentDataLayout.SettingsRelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
                File.WriteAllText(settingsPath, SettingsJson);

                Assert.AreEqual(folder, DesktopAgentDataLayout.FindDataFolder(localLow));

                var data = DesktopAgentAppData.Load(folder);
                Assert.AreEqual(4, data.Services.Count);
                Assert.IsEmpty(data.Characters);
                Assert.IsEmpty(data.Problems);

                // 追加した .cmpn は Characters/<UUID>/ に展開される。. で始まるのは作業用のフォルダ、マニフェストのないフォルダは個別に置いたバンドル
                string characters = Path.Combine(folder, DesktopAgentDataLayout.CharactersRelativePath);
                Directory.CreateDirectory(Path.Combine(characters, "371a713e-e6fd-49df-be93-bfb499b6cfd6"));
                File.WriteAllText(Path.Combine(characters, "371a713e-e6fd-49df-be93-bfb499b6cfd6", CharacterPackage.ManifestFileName), LuxManifest);
                Directory.CreateDirectory(Path.Combine(characters, ".import-temp"));
                File.WriteAllText(Path.Combine(characters, ".import-temp", CharacterPackage.ManifestFileName), LuxManifest.Replace("371a713e", "99999999"));
                Directory.CreateDirectory(Path.Combine(characters, "loose-bundle"));
                File.WriteAllText(Path.Combine(characters, "index.json"), "{}");

                data = DesktopAgentAppData.Load(folder);
                Assert.AreEqual(1, data.Characters.Count);
                Assert.AreEqual("Lux", data.FindCharacter("371a713e-e6fd-49df-be93-bfb499b6cfd6").displayName);
                Assert.IsEmpty(data.Problems);
            }
            finally
            {
                if (Directory.Exists(localLow)) Directory.Delete(localLow, true);
            }
        }
    }
}

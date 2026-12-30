using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public class ModArchiveTests : IDisposable
    {
        // Solid LZMA2 7z made by 7-Zip, with directory entries for every folder:
        //   TestGame/Binaries/Win64/dwmapi.dll          = "dll-data"
        //   TestGame/Content/Paks/~mods/UltraPlus.pak   = "pak-data"
        private const string SolidSevenZipBase64 =
            "N3q8ryccAASsy4JJvAAAAAAAAAAiAAAAAAAAAJDKHX0BAA9kbGwtZGF0YXBhay1kYXRhAAAAgTMHrg/PObAMB8hDf0Gx+v3i+3npbTzby8BY611RrTa3ij4IKsy7f2g8RNl3ZZRHKSscDc2yjRTbqYtoI4/VcnYY+z2iADw9kgTZZPzi6md68JTpQsaE3ppdM7ysfep8EzWCDvmiOeeu/wLmIGpSymzlv1C4yTNyHMkxDNbg/lDr+gmEowcazYCed/vUKX1KSwjGIsCURvTEsSdRr2eATE9vKBEiNBcGFAEJgKgABwsBAAEjAwEBBV0AEAAADIHeCgFfgvHrAAA=";

        private readonly string _root = Path.Combine(Path.GetTempPath(), "uplus-mod-archive-" + Guid.NewGuid().ToString("N"));

        public ModArchiveTests() => Directory.CreateDirectory(_root);

        public void Dispose() => Directory.Delete(_root, true);

        [Fact]
        public void SolidSevenZip_ListsOnlyFilesAndReadsLaterFileAfterSkippingEarlierOne()
        {
            using var archive = ModArchive.Open(Convert.FromBase64String(SolidSevenZipBase64));

            Assert.Equal(
                new[] { "TestGame/Binaries/Win64/dwmapi.dll", "TestGame/Content/Paks/~mods/UltraPlus.pak" },
                archive.Files.Select(file => file.FullName.Replace('\\', '/')));

            var read = new Dictionary<string, string>();
            archive.ReadFiles((file, open) =>
            {
                if (!file.FullName.EndsWith(".pak", StringComparison.Ordinal)) return;
                using var reader = new StreamReader(open());
                read[file.FullName.Replace('\\', '/')] = reader.ReadToEnd();
            });

            Assert.Equal("pak-data", Assert.Single(read).Value);
        }

        [Fact]
        public void Open_DetectsSevenZipFromContentRegardlessOfFileName()
        {
            // Downloads land in extensionless temp files, and users rename packages.
            var path = Path.Combine(_root, "Game Ultra v1.0.zip");
            File.WriteAllBytes(path, Convert.FromBase64String(SolidSevenZipBase64));

            using var archive = ModArchive.Open(path);

            Assert.Equal(2, archive.Files.Count);
        }
    }
}

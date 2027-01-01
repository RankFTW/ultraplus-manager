using System.Text;
using UltraPlusModManager.Services;
using Xunit;

namespace UltraPlusModManager.Tests.Services
{
    public class ArchiveInstallTransactionTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "uplus-install-transaction-" + Guid.NewGuid().ToString("N"));

        public ArchiveInstallTransactionTests() => Directory.CreateDirectory(_root);

        public void Dispose() => Directory.Delete(_root, true);

        [Fact]
        public void DisposeWithoutCommit_RestoresReplacedFilesAndRemovesNewOnes()
        {
            var replaced = Path.Combine(_root, "Paks", "UltraPlus.pak");
            var added = Path.Combine(_root, "Binaries", "dwmapi.dll");
            Directory.CreateDirectory(Path.GetDirectoryName(replaced)!);
            File.WriteAllText(replaced, "old");

            using (var transaction = new ArchiveInstallTransaction())
            {
                Write(transaction, replaced, "new");
                Write(transaction, replaced, "newer"); // same path twice must keep the original backup
                Write(transaction, added, "new");
            }

            Assert.Equal("old", File.ReadAllText(replaced));
            Assert.False(File.Exists(added));
            Assert.Equal(new[] { replaced }, Directory.GetFiles(_root, "*", SearchOption.AllDirectories));
        }

        [Fact]
        public void Commit_KeepsNewFilesAndDiscardsBackups()
        {
            var replaced = Path.Combine(_root, "UltraPlus.pak");
            File.WriteAllText(replaced, "old");

            using (var transaction = new ArchiveInstallTransaction())
            {
                Write(transaction, replaced, "new");
                transaction.Commit();
            }

            Assert.Equal("new", File.ReadAllText(replaced));
            Assert.Equal(new[] { replaced }, Directory.GetFiles(_root));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RemoveFile_FollowsTheSameTransactionAsTheUpdate(bool commit)
        {
            var obsolete = Path.Combine(_root, "dxil.dll");
            var current = Path.Combine(_root, "main.dll");
            var unrelated = Path.Combine(_root, "user.ini");
            File.WriteAllText(obsolete, "old helper");
            File.WriteAllText(current, "old mod");
            File.WriteAllText(unrelated, "my settings");

            using (var transaction = new ArchiveInstallTransaction())
            {
                Write(transaction, current, "new mod");
                transaction.RemoveFile(obsolete);
                transaction.RemoveFile(obsolete);
                transaction.RemoveFile(Path.Combine(_root, "missing", "another.dll"));
                Assert.False(File.Exists(obsolete));
                Assert.Equal(new[] { current }, transaction.WrittenFiles);
                Assert.Throws<InvalidOperationException>(() => transaction.RemoveFile(current));
                if (commit) transaction.Commit();
            }

            Assert.Equal("my settings", File.ReadAllText(unrelated));
            Assert.Equal(commit ? "new mod" : "old mod", File.ReadAllText(current));
            Assert.Equal(!commit, File.Exists(obsolete));
            if (!commit) Assert.Equal("old helper", File.ReadAllText(obsolete));
            Assert.Empty(Directory.GetFiles(_root, "*" + ArchiveInstallTransaction.BackupSuffixPrefix + "*"));
        }

        [Fact]
        public void RemoveFile_AfterCommitDoesNotTouchTheFile()
        {
            var path = Path.Combine(_root, "main.dll");
            File.WriteAllText(path, "original");
            using var transaction = new ArchiveInstallTransaction();
            transaction.Commit();
            Assert.Throws<InvalidOperationException>(() => transaction.RemoveFile(path));
            Assert.Equal("original", File.ReadAllText(path));
        }

        private static void Write(ArchiveInstallTransaction transaction, string path, string content)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
            transaction.WriteFile(path, stream);
        }
    }
}

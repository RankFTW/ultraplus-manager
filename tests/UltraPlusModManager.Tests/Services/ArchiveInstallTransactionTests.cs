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

        private static void Write(ArchiveInstallTransaction transaction, string path, string content)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
            transaction.WriteFile(path, stream);
        }
    }
}

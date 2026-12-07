using AcuCleaner.Models;
using AcuCleaner.Services;
using AcuCleaner.Services.Common;

namespace UnitTests
{
    [TestClass]
    public sealed class ExtensionsTests
    {
        [TestMethod]
        [DataRow(@"C:\Sites\MyApp", "MyApp")]
        [DataRow(@"C:\Sites\MyApp\", "")]
        [DataRow("MyApp", "MyApp")]
        [DataRow("", "")]
        public void GetCurrentFolder_ReturnsLastBackslashSegment(string path, string expected)
        {
            Assert.AreEqual(expected, Extensions.GetCurrentFolder(path));
        }

        [TestMethod]
        [DataRow(@"\App\", "App")]
        [DataRow("/App/", "App")]
        [DataRow(@"\/App/\", "App")]
        [DataRow("App", "App")]
        [DataRow(@"C:\Sites\App\", @"C:\Sites\App")]
        [DataRow("", "")]
        public void NormalizePath_TrimsLeadingAndTrailingSeparators(string input, string expected)
        {
            Assert.AreEqual(expected, input.NormalizePath());
        }

        [TestMethod]
        public void ExcludeStandardFolders_Paths_RemovesStandardFoldersCaseInsensitively()
        {
            var paths = new[]
            {
                @"C:\Root\App1",
                @"C:\Root\Logs",
                @"C:\Root\nodejs",
                @"C:\Root\Report Designer",
                @"C:\Root\App2",
            };

            var result = paths.ExcludeStandardFolders();

            CollectionAssert.AreEqual(new[] { @"C:\Root\App1", @"C:\Root\App2" }, result);
        }

        [TestMethod]
        [DataRow("TemporaryAspFiles")]
        [DataRow("Snapshots")]
        [DataRow("Customization")]
        [DataRow("BackUp")]
        public void ExcludeStandardFolders_Paths_KeepsSpecialFoldersHandledByFileSystemManager(string folder)
        {
            var result = new[] { @"C:\Root\" + folder }.ExcludeStandardFolders();

            Assert.HasCount(1, result);
        }

        [TestMethod]
        public void ExcludeStandardFolders_Paths_EmptyInput_ReturnsEmpty()
        {
            Assert.IsEmpty(Array.Empty<string>().ExcludeStandardFolders());
        }

        [TestMethod]
        public void ExcludeStandardFolders_Apps_RemovesAppsLocatedInStandardFolders()
        {
            var apps = new[]
            {
                new IISApp { InstanceName = "A", Path = @"C:\Root\A" },
                new IISApp { InstanceName = "Snap", Path = @"C:\Root\Snapshots" },
                new IISApp { InstanceName = "Bak", Path = @"C:\Root\BACKUP" },
                new IISApp { InstanceName = "Custom", Path = @"C:\Root\Customization" },
                new IISApp { InstanceName = "Tmp", Path = @"C:\Root\TemporaryAspFiles" },
                new IISApp { InstanceName = "Logs", Path = @"C:\Root\Logs" },
                new IISApp { InstanceName = "B", Path = @"C:\Root\B" },
            };

            var result = apps.ExcludeStandardFolders().Select(a => a.InstanceName).ToList();

            CollectionAssert.AreEqual(new[] { "A", "B" }, result);
        }

        [TestMethod]
        public void ExcludeStandardSqlDatabases_RemovesSystemDatabasesCaseInsensitively()
        {
            var apps = new[]
            {
                new IISApp { DatabaseName = "master" },
                new IISApp { DatabaseName = "MODEL" },
                new IISApp { DatabaseName = "msdb" },
                new IISApp { DatabaseName = "TempDB" },
                new IISApp { DatabaseName = "Acumatica" },
                new IISApp { DatabaseName = string.Empty },
            };

            var result = apps.ExcludeStandardSqlDatabases().Select(a => a.DatabaseName).ToList();

            CollectionAssert.AreEqual(new[] { "Acumatica", string.Empty }, result);
        }
    }
}

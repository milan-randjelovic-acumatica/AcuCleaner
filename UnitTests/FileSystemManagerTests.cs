using AcuCleaner.Services.Common;
using AcuCleaner.Services.FileSystem;

namespace UnitTests
{
    [TestClass]
    public sealed class FileSystemManagerTests
    {
        private TempDirectory _temp = null!;
        private ListProgress _progress = null!;
        private FileSystemManager _manager = null!;

        [TestInitialize]
        public void Setup()
        {
            _temp = new TempDirectory();
            _progress = new ListProgress();
            _manager = new FileSystemManager(_progress);
        }

        [TestCleanup]
        public void Cleanup() => _temp.Dispose();

        private static CleanupParameters Params(params IISApp[] apps) => new CleanupParameters { Apps = apps };

        private string CreateFolderWithFile(params string[] segments)
        {
            var folder = _temp.CreateSubDirectory(segments);
            File.WriteAllText(Path.Combine(folder, "file.txt"), "content");
            return folder;
        }

        private static CleanupParameters OnlyEnabled(IISApp app, Action<CleanupParameters> enable)
        {
            var parameters = new CleanupParameters
            {
                Apps = new[] { app },
                CleanupFiles = false,
                CleanupAspTemp = false,
                CleanupSnapshots = false,
                CleanupCustomizations = false,
                CleanupBackups = false,
            };
            enable(parameters);
            return parameters;
        }

        [TestMethod]
        public void GetAllApps_ThrowsNotImplemented()
        {
            Assert.ThrowsExactly<NotImplementedException>(() => _manager.GetAllApps());
        }

        [TestMethod]
        public void GetAppsForCleanup_NewFolder_CreatesInactiveAppUnderRoot()
        {
            _temp.CreateSubDirectory("Orphan");
            var parameters = Params(new IISApp { InstanceName = "Existing", RootPath = _temp.Path });

            var result = _manager.GetAppsForCleanup(parameters).ToList();

            var orphan = result.Single(a => a.InstanceName == "Orphan");
            Assert.AreEqual(Path.Combine(_temp.Path, "Orphan"), orphan.Path);
            Assert.AreEqual(_temp.Path, orphan.RootPath);
            Assert.IsFalse(orphan.Active);
            Assert.AreEqual(string.Empty, orphan.DatabaseName);
            Assert.AreNotEqual(DateTime.MinValue, orphan.InstalledOn);
        }

        [TestMethod]
        public void GetAppsForCleanup_ExistingApp_IsUpdatedInPlaceAndKeepsActiveFlag()
        {
            var folder = _temp.CreateSubDirectory("Live");
            var live = new IISApp { InstanceName = "Live", RootPath = _temp.Path, Active = true };

            var result = _manager.GetAppsForCleanup(Params(live)).ToList();

            Assert.HasCount(1, result);
            Assert.AreSame(live, result[0]);
            Assert.AreEqual(folder, live.Path);
            Assert.IsTrue(live.Active);
            Assert.AreNotEqual(DateTime.MinValue, live.InstalledOn);
        }

        [TestMethod]
        public void GetAppsForCleanup_ExistingAppWithInstalledOn_KeepsIt()
        {
            _temp.CreateSubDirectory("Live");
            var installedOn = new DateTime(2020, 1, 2, 3, 4, 5);
            var live = new IISApp { InstanceName = "Live", RootPath = _temp.Path, InstalledOn = installedOn };

            _manager.GetAppsForCleanup(Params(live)).ToList();

            Assert.AreEqual(installedOn, live.InstalledOn);
        }

        [TestMethod]
        public void GetAppsForCleanup_StandardFolders_AreExcluded()
        {
            _temp.CreateSubDirectory("Logs");
            _temp.CreateSubDirectory("NodeJS");
            _temp.CreateSubDirectory("Data");
            var parameters = Params(new IISApp { InstanceName = "Existing", RootPath = _temp.Path });

            var result = _manager.GetAppsForCleanup(parameters).ToList();

            CollectionAssert.AreEqual(new[] { "Existing" }, result.Select(a => a.InstanceName).ToList());
        }

        [TestMethod]
        public void GetAppsForCleanup_TemporaryAspFilesSubfolder_SetsAspTempPathOnMatchingApp()
        {
            _temp.CreateSubDirectory("App1");
            var aspTemp = _temp.CreateSubDirectory("TemporaryAspFiles", "App1");
            var app = new IISApp { InstanceName = "App1", RootPath = _temp.Path };

            _manager.GetAppsForCleanup(Params(app)).ToList();

            Assert.AreEqual(aspTemp, app.AspTempFilesPath);
        }

        [TestMethod]
        public void GetAppsForCleanup_SnapshotsSubfolder_SetsSnapshotPath()
        {
            var snapshot = _temp.CreateSubDirectory("Snapshots", "App1");
            var app = new IISApp { InstanceName = "App1", RootPath = _temp.Path };

            _manager.GetAppsForCleanup(Params(app)).ToList();

            Assert.AreEqual(snapshot, app.SnapshotPath);
        }

        [TestMethod]
        public void GetAppsForCleanup_CustomizationSubfolder_SetsCustomizationPath()
        {
            var customization = _temp.CreateSubDirectory("Customization", "App1");
            var app = new IISApp { InstanceName = "App1", RootPath = _temp.Path };

            _manager.GetAppsForCleanup(Params(app)).ToList();

            Assert.AreEqual(customization, app.CustomizationPath);
        }

        [TestMethod]
        public void GetAppsForCleanup_BackUpSitesSubfolder_SetsBackupPath()
        {
            var backup = _temp.CreateSubDirectory("BackUp", "Sites", "App1");
            var app = new IISApp { InstanceName = "App1", RootPath = _temp.Path };

            _manager.GetAppsForCleanup(Params(app)).ToList();

            Assert.AreEqual(backup, app.BackupPath);
        }

        [TestMethod]
        public void GetAppsForCleanup_SpecialFolderWithoutMatchingApp_CreatesOrphanWithOnlyThatPath()
        {
            var snapshot = _temp.CreateSubDirectory("Snapshots", "Orphan");
            var parameters = Params(new IISApp { InstanceName = "Existing", RootPath = _temp.Path });

            var result = _manager.GetAppsForCleanup(parameters).ToList();

            var orphan = result.Single(a => a.InstanceName == "Orphan");
            Assert.AreEqual(snapshot, orphan.SnapshotPath);
            Assert.AreEqual(string.Empty, orphan.Path);
            Assert.AreEqual(Path.Combine(_temp.Path, "Snapshots"), orphan.RootPath);
            Assert.IsFalse(orphan.Active);
        }

        [TestMethod]
        public void GetAppsForCleanup_AppsMatchedCaseInsensitively()
        {
            var folder = _temp.CreateSubDirectory("MYAPP");
            var app = new IISApp { InstanceName = "myapp", RootPath = _temp.Path };

            var result = _manager.GetAppsForCleanup(Params(app)).ToList();

            Assert.HasCount(1, result);
            Assert.AreEqual(folder, app.Path);
        }

        [TestMethod]
        public void GetAppsForCleanup_NoApps_ReturnsEmpty()
        {
            Assert.IsEmpty(_manager.GetAppsForCleanup(Params()));
        }

        [TestMethod]
        public void GetAppsForCleanup_AppsWithEmptyInstanceName_AreNotReturned()
        {
            var result = _manager.GetAppsForCleanup(Params(new IISApp { InstanceName = string.Empty, RootPath = _temp.Path }));

            Assert.IsEmpty(result);
        }

        [TestMethod]
        public void CleanupAppFolders_DeletesFolderRecursivelyAndReportsProgress()
        {
            var folder = CreateFolderWithFile("App1", "nested");
            var appFolder = Path.Combine(_temp.Path, "App1");
            var app = new IISApp { InstanceName = "App1", Path = appFolder };

            _manager.CleanupAppFolders(Params(app));

            Assert.IsFalse(Directory.Exists(appFolder));
            Assert.IsTrue(Directory.Exists(_temp.Path));
            Assert.Contains($"Cleaning folders 1/1: {appFolder}", _progress.Messages);
            Assert.Contains($"Successfully deleted folder: {appFolder}", _progress.Messages);
        }

        [TestMethod]
        public void CleanupAppFolders_ReadOnlyFile_IsStillDeleted()
        {
            var folder = CreateFolderWithFile("App1");
            File.SetAttributes(Path.Combine(folder, "file.txt"), FileAttributes.ReadOnly);

            _manager.CleanupAppFolders(Params(new IISApp { InstanceName = "App1", Path = folder }));

            Assert.IsFalse(Directory.Exists(folder));
        }

        [TestMethod]
        public void CleanupAppFolders_MissingOrEmptyPath_IsSkipped()
        {
            var apps = new[]
            {
                new IISApp { InstanceName = "Empty", Path = string.Empty },
                new IISApp { InstanceName = "Missing", Path = Path.Combine(_temp.Path, "Missing") },
            };

            _manager.CleanupAppFolders(Params(apps));

            Assert.IsEmpty(_progress);
        }

        [TestMethod]
        public void CleanupAppFolders_ParameterlessConstructor_DoesNotThrow()
        {
            var folder = CreateFolderWithFile("App1");

            new FileSystemManager().CleanupAppFolders(Params(new IISApp { InstanceName = "App1", Path = folder }));

            Assert.IsFalse(Directory.Exists(folder));
        }

        [TestMethod]
        public void CleanupAspTempFolders_DeletesOnlyAspTempFolder()
        {
            var appFolder = CreateFolderWithFile("App1");
            var aspTemp = CreateFolderWithFile("TemporaryAspFiles", "App1");
            var app = new IISApp { InstanceName = "App1", Path = appFolder, AspTempFilesPath = aspTemp };

            _manager.CleanupAspTempFolders(Params(app));

            Assert.IsFalse(Directory.Exists(aspTemp));
            Assert.IsTrue(Directory.Exists(appFolder));
            Assert.Contains($"Successfully deleted ASP temp files: {aspTemp}", _progress.Messages);
        }

        [TestMethod]
        public void CleanupSnapshotFolders_DeletesOnlySnapshotFolder()
        {
            var appFolder = CreateFolderWithFile("App1");
            var snapshot = CreateFolderWithFile("Snapshots", "App1");
            var app = new IISApp { InstanceName = "App1", Path = appFolder, SnapshotPath = snapshot };

            _manager.CleanupSnapshotFolders(Params(app));

            Assert.IsFalse(Directory.Exists(snapshot));
            Assert.IsTrue(Directory.Exists(appFolder));
            Assert.Contains($"Successfully deleted snapshot files: {snapshot}", _progress.Messages);
        }

        [TestMethod]
        public void CleanupCustomizationFolders_DeletesOnlyCustomizationFolder()
        {
            var appFolder = CreateFolderWithFile("App1");
            var customization = CreateFolderWithFile("Customization", "App1");
            var app = new IISApp { InstanceName = "App1", Path = appFolder, CustomizationPath = customization };

            _manager.CleanupCustomizationFolders(Params(app));

            Assert.IsFalse(Directory.Exists(customization));
            Assert.IsTrue(Directory.Exists(appFolder));
            Assert.Contains($"Successfully deleted customization files: {customization}", _progress.Messages);
        }

        [TestMethod]
        public void CleanupBackupFolders_DeletesOnlyBackupFolder()
        {
            var appFolder = CreateFolderWithFile("App1");
            var backup = CreateFolderWithFile("BackUp", "Sites", "App1");
            var app = new IISApp { InstanceName = "App1", Path = appFolder, BackupPath = backup };

            _manager.CleanupBackupFolders(Params(app));

            Assert.IsFalse(Directory.Exists(backup));
            Assert.IsTrue(Directory.Exists(appFolder));
            Assert.Contains($"Successfully deleted backup files: {backup}", _progress.Messages);
        }

        [TestMethod]
        public void Cleanup_AllFlagsEnabled_DeletesEveryFolderType()
        {
            var app = new IISApp
            {
                InstanceName = "App1",
                Path = CreateFolderWithFile("App1"),
                AspTempFilesPath = CreateFolderWithFile("TemporaryAspFiles", "App1"),
                SnapshotPath = CreateFolderWithFile("Snapshots", "App1"),
                CustomizationPath = CreateFolderWithFile("Customization", "App1"),
                BackupPath = CreateFolderWithFile("BackUp", "Sites", "App1"),
            };

            _manager.Cleanup(Params(app));

            Assert.IsFalse(Directory.Exists(app.Path));
            Assert.IsFalse(Directory.Exists(app.AspTempFilesPath));
            Assert.IsFalse(Directory.Exists(app.SnapshotPath));
            Assert.IsFalse(Directory.Exists(app.CustomizationPath));
            Assert.IsFalse(Directory.Exists(app.BackupPath));
        }

        [TestMethod]
        public void Cleanup_AllFlagsDisabled_DeletesNothing()
        {
            var app = new IISApp
            {
                InstanceName = "App1",
                Path = CreateFolderWithFile("App1"),
                AspTempFilesPath = CreateFolderWithFile("TemporaryAspFiles", "App1"),
                SnapshotPath = CreateFolderWithFile("Snapshots", "App1"),
                CustomizationPath = CreateFolderWithFile("Customization", "App1"),
                BackupPath = CreateFolderWithFile("BackUp", "Sites", "App1"),
            };

            _manager.Cleanup(OnlyEnabled(app, _ => { }));

            Assert.IsTrue(Directory.Exists(app.Path));
            Assert.IsTrue(Directory.Exists(app.AspTempFilesPath));
            Assert.IsTrue(Directory.Exists(app.SnapshotPath));
            Assert.IsTrue(Directory.Exists(app.CustomizationPath));
            Assert.IsTrue(Directory.Exists(app.BackupPath));
            Assert.IsEmpty(_progress);
        }

        [TestMethod]
        public void Cleanup_OnlyFilesFlag_DeletesOnlyAppFolder()
        {
            var app = new IISApp
            {
                InstanceName = "App1",
                Path = CreateFolderWithFile("App1"),
                SnapshotPath = CreateFolderWithFile("Snapshots", "App1"),
            };

            _manager.Cleanup(OnlyEnabled(app, p => p.CleanupFiles = true));

            Assert.IsFalse(Directory.Exists(app.Path));
            Assert.IsTrue(Directory.Exists(app.SnapshotPath));
        }

        [TestMethod]
        public void Cleanup_OnlySnapshotsFlag_DeletesOnlySnapshots()
        {
            var app = new IISApp
            {
                InstanceName = "App1",
                Path = CreateFolderWithFile("App1"),
                SnapshotPath = CreateFolderWithFile("Snapshots", "App1"),
            };

            _manager.Cleanup(OnlyEnabled(app, p => p.CleanupSnapshots = true));

            Assert.IsTrue(Directory.Exists(app.Path));
            Assert.IsFalse(Directory.Exists(app.SnapshotPath));
        }

        [TestMethod]
        public void PrepareDirectoryForDeletion_ClearsReadOnlyAttributesRecursively()
        {
            var root = _temp.CreateSubDirectory("Tree");
            var nested = _temp.CreateSubDirectory("Tree", "nested");
            var file = Path.Combine(nested, "locked.txt");
            File.WriteAllText(file, "x");
            File.SetAttributes(file, FileAttributes.ReadOnly);

            _manager.PrepareDirectoryForDeletion(root);

            Assert.AreEqual(FileAttributes.Normal, File.GetAttributes(file));
        }

        [TestMethod]
        public void GrantFullControl_NonExistentPath_DoesNothing()
        {
            _manager.GrantFullControl(Path.Combine(_temp.Path, "missing"));
        }

        [TestMethod]
        public void OpenInExplorer_NonExistentPath_ReportsNotFound()
        {
            var path = Path.Combine(_temp.Path, "missing");

            _manager.OpenInExplorer(path);

            CollectionAssert.AreEqual(new[] { $"Path not found: {path}" }, _progress.Messages);
        }
    }
}

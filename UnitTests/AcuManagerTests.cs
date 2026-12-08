using AcuCleaner.Models;
using AcuCleaner.Services;
using AcuCleaner.Services.Common;
using System.Reflection;

namespace UnitTests
{
    [TestClass]
    public sealed class AcuManagerTests
    {
        private static readonly DateTime Cutoff = new DateTime(2024, 6, 1);

        private static AcuManager CreateManager(params ICleanupService[] services)
        {
            var manager = new AcuManager(new ListProgress());
            if (services.Length > 0)
            {
                // Real services hit IIS, SQL Server and the registry, so swap them for fakes.
                typeof(AcuManager)
                    .GetProperty("_cleanupServices", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(manager, services.ToList());
            }

            manager.FilterParameters.CutoffDate = Cutoff;
            return manager;
        }

        private static AcuManager CreateManagerWithApps(params IISApp[] apps)
        {
            var manager = CreateManager(new FakeCleanupService());
            typeof(AcuManager)
                .GetField("_apps", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(manager, apps.ToList());
            return manager;
        }

        private static IISApp App(string name, bool active = true, string path = "p", DateTime? installedOn = null) =>
            new IISApp
            {
                InstanceName = name,
                Active = active,
                Path = path,
                InstalledOn = installedOn ?? new DateTime(2024, 1, 1),
            };

        private static List<string> Names(IAppsCollection collection) => collection.ToList().Select(a => a.InstanceName).ToList();

        [TestMethod]
        public void Constructor_CreatesAllManagersAndDefaultParameters()
        {
            var manager = new AcuManager(new ListProgress());

            Assert.IsNotNull(manager.IISManager);
            Assert.IsNotNull(manager.DatabaseManager);
            Assert.IsNotNull(manager.FileSystemManager);
            Assert.IsNotNull(manager.RegistryManager);
            Assert.IsNotNull(manager.WebConfigManager);
            Assert.IsNotNull(manager.CleanupParameters);
            Assert.IsNotNull(manager.FilterParameters);
            Assert.IsEmpty(manager.ToList());
        }

        [TestMethod]
        public void GetAllInstances_ReturnsSameInstanceForChaining()
        {
            var manager = CreateManager(new FakeCleanupService());

            Assert.AreSame(manager, manager.GetAllInstances());
        }

        [TestMethod]
        public void GetAllInstances_UsesItsOwnParametersForEveryService()
        {
            var first = new FakeCleanupService();
            var second = new FakeCleanupService();
            var manager = CreateManager(first, second);

            manager.GetAllInstances();

            var scanParameters = first.GetAppsForCleanupCalls.Single();
            Assert.AreNotSame(manager.CleanupParameters, scanParameters);
            Assert.AreSame(scanParameters, second.GetAppsForCleanupCalls.Single());
        }

        [TestMethod]
        public void GetAllInstances_DoesNotChangeAppsSelectedForCleanup()
        {
            var selected = App("Selected");
            var manager = CreateManager(new FakeCleanupService(App("Selected"), App("Other"), App("Another")));
            manager.CleanupParameters.Apps = new List<IISApp> { selected };

            manager.GetAllInstances();

            CollectionAssert.AreEqual(new[] { selected }, manager.CleanupParameters.Apps.ToList());
        }

        [TestMethod]
        public void GetAllInstances_MergesAppsFromAllServicesDistinctByInstanceName()
        {
            var fromFirst = App("A");
            var fromSecond = App("B");
            var duplicateOfA = App("A");
            var manager = CreateManager(
                new FakeCleanupService(fromFirst, fromSecond),
                new FakeCleanupService(duplicateOfA, App("C")));

            var result = manager.GetAllInstances().ToList();

            CollectionAssert.AreEquivalent(new[] { "A", "B", "C" }, result.Select(a => a.InstanceName).ToList());
            Assert.AreSame(fromFirst, result.Single(a => a.InstanceName == "A"));
        }

        [TestMethod]
        public void GetAllInstances_IgnoresAppsAlreadyInCleanupParameters()
        {
            var manager = CreateManager(new FakeCleanupService(App("New")));
            manager.CleanupParameters.Apps = new[] { App("Existing") };

            var result = manager.GetAllInstances().ToList();

            CollectionAssert.AreEqual(new[] { "New" }, result.Select(a => a.InstanceName).ToList());
        }

        [TestMethod]
        public void GetAllInstances_ServicesReturnNothing_YieldsEmptyList()
        {
            var manager = CreateManager(new FakeCleanupService(), new FakeCleanupService());

            Assert.IsEmpty(manager.GetAllInstances().ToList());
        }

        [TestMethod]
        public void Filter_ActiveAndJunkShown_KeepsBoth()
        {
            var manager = CreateManagerWithApps(App("Active", active: true), App("Junk", active: false));

            CollectionAssert.AreEquivalent(new[] { "Active", "Junk" }, Names(manager.Filter()));
        }

        [TestMethod]
        public void Filter_HideJunk_KeepsOnlyActive()
        {
            var manager = CreateManagerWithApps(App("Active", active: true), App("Junk", active: false));
            manager.FilterParameters.ShowJunk = false;

            CollectionAssert.AreEqual(new[] { "Active" }, Names(manager.Filter()));
        }

        [TestMethod]
        public void Filter_HideActive_KeepsOnlyJunk()
        {
            var manager = CreateManagerWithApps(App("Active", active: true), App("Junk", active: false));
            manager.FilterParameters.ShowActiveApps = false;

            CollectionAssert.AreEqual(new[] { "Junk" }, Names(manager.Filter()));
        }

        [TestMethod]
        public void Filter_CutoffDate_ExcludesAppsInstalledAfterCutoffButIncludesCutoffDay()
        {
            var manager = CreateManagerWithApps(
                App("Old", installedOn: Cutoff.AddDays(-1)),
                App("OnCutoffDay", installedOn: Cutoff.AddHours(15)),
                App("New", installedOn: Cutoff.AddDays(1)));

            CollectionAssert.AreEquivalent(new[] { "Old", "OnCutoffDay" }, Names(manager.Filter()));
        }

        [TestMethod]
        public void Filter_AppWithNoPaths_IsExcluded()
        {
            var manager = CreateManagerWithApps(App("Empty", path: string.Empty), App("WithPath"));

            CollectionAssert.AreEqual(new[] { "WithPath" }, Names(manager.Filter()));
        }

        [TestMethod]
        public void Filter_CategoryHidden_ExcludesAppsThatOnlyHaveThatCategory()
        {
            var manager = CreateManagerWithApps(App("FilesOnly"), new IISApp { InstanceName = "DbOnly", DatabaseName = "db", InstalledOn = new DateTime(2024, 1, 1) });
            manager.FilterParameters.ShowFiles = false;

            CollectionAssert.AreEqual(new[] { "DbOnly" }, Names(manager.Filter()));
        }

        [TestMethod]
        [DataRow(nameof(IISApp.DatabaseName), nameof(FilterParameters.ShowDatabases))]
        [DataRow(nameof(IISApp.Path), nameof(FilterParameters.ShowFiles))]
        [DataRow(nameof(IISApp.AspTempFilesPath), nameof(FilterParameters.ShowAspTempFiles))]
        [DataRow(nameof(IISApp.SnapshotPath), nameof(FilterParameters.ShowSnapshots))]
        [DataRow(nameof(IISApp.CustomizationPath), nameof(FilterParameters.ShowCustomizations))]
        [DataRow(nameof(IISApp.BackupPath), nameof(FilterParameters.ShowBackups))]
        [DataRow(nameof(IISApp.RegistryPath), nameof(FilterParameters.ShowRegistry))]
        public void Filter_EachCategory_IsGovernedByItsOwnShowFlag(string appProperty, string filterProperty)
        {
            var app = new IISApp { InstanceName = "A", InstalledOn = new DateTime(2024, 1, 1) };
            typeof(IISApp).GetProperty(appProperty)!.SetValue(app, "value");

            var onlyThisCategory = CreateManagerWithApps(app);
            SetCategoryFlags(onlyThisCategory.FilterParameters, name => name == filterProperty);
            Assert.HasCount(1, onlyThisCategory.Filter().ToList());

            var everythingElse = CreateManagerWithApps(app);
            SetCategoryFlags(everythingElse.FilterParameters, name => name != filterProperty);
            Assert.IsEmpty(everythingElse.Filter().ToList());
        }

        private static void SetCategoryFlags(FilterParameters parameters, Func<string, bool> value)
        {
            var categoryFlags = typeof(FilterParameters).GetProperties()
                .Where(p => p.PropertyType == typeof(bool)
                    && p.Name != nameof(FilterParameters.ShowActiveApps)
                    && p.Name != nameof(FilterParameters.ShowJunk));

            foreach (var flag in categoryFlags)
            {
                flag.SetValue(parameters, value(flag.Name));
            }
        }

        [TestMethod]
        public void OrderBy_SortsUsingKeySelector()
        {
            var manager = CreateManagerWithApps(App("C"), App("A"), App("B"));

            CollectionAssert.AreEqual(new[] { "A", "B", "C" }, Names(manager.OrderBy(a => a.InstanceName)));
        }

        [TestMethod]
        public void AddRowNumbers_AssignsSequentialIdsStartingAtOneInCurrentOrder()
        {
            var manager = CreateManagerWithApps(App("C"), App("A"), App("B"));

            var result = manager.OrderBy(a => a.InstanceName).AddRowNumbers().ToList();

            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, result.Select(a => a.Id).ToList());
            CollectionAssert.AreEqual(new[] { "A", "B", "C" }, result.Select(a => a.InstanceName).ToList());
        }

        [TestMethod]
        public void FluentChain_FilterOrderNumber_ProducesExpectedList()
        {
            var manager = CreateManagerWithApps(
                App("Z", active: true),
                App("Junk", active: false),
                App("Y", active: true, installedOn: Cutoff.AddDays(5)),
                App("A", active: true));
            manager.FilterParameters.ShowJunk = false;

            var result = manager.Filter().OrderBy(a => a.InstanceName).AddRowNumbers().ToList();

            CollectionAssert.AreEqual(new[] { "A", "Z" }, result.Select(a => a.InstanceName).ToList());
            CollectionAssert.AreEqual(new[] { 1, 2 }, result.Select(a => a.Id).ToList());
        }

        [TestMethod]
        public void Cleanup_InvokesCleanupOnEveryServiceWithCleanupParameters()
        {
            var first = new FakeCleanupService();
            var second = new FakeCleanupService();
            var manager = CreateManager(first, second);

            manager.Cleanup();

            Assert.AreSame(manager.CleanupParameters, first.CleanupCalls.Single());
            Assert.AreSame(manager.CleanupParameters, second.CleanupCalls.Single());
        }

        [TestMethod]
        public void Cleanup_ReplacingCleanupParametersMidRun_StillUsesTheOriginalForEveryService()
        {
            var original = new CleanupParameters { Apps = new List<IISApp> { App("Selected") } };
            AcuManager? manager = null;
            var first = new FakeCleanupService { OnCleanup = () => manager!.CleanupParameters = new CleanupParameters { Apps = new List<IISApp> { App("Everything") } } };
            var second = new FakeCleanupService();
            manager = CreateManager(first, second);
            manager.CleanupParameters = original;

            manager.Cleanup();

            Assert.AreSame(original, first.CleanupCalls.Single());
            Assert.AreSame(original, second.CleanupCalls.Single());
        }
    }
}

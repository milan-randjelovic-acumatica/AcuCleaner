using AcuCleaner.Models;
using AcuCleaner.Services.Common;
using AcuCleaner.Services.FileSystem;
using System.Xml.Linq;

namespace UnitTests
{
    [TestClass]
    public sealed class WebConfigManagerTests
    {
        private TempDirectory _temp = null!;
        private ListProgress _progress = null!;
        private WebConfigManager _manager = null!;

        [TestInitialize]
        public void Setup()
        {
            _temp = new TempDirectory();
            _progress = new ListProgress();
            _manager = new WebConfigManager(_progress);
        }

        [TestCleanup]
        public void Cleanup() => _temp.Dispose();

        private IISApp CreateApp(string name, string webConfigContent)
        {
            var folder = _temp.CreateSubDirectory(name);
            File.WriteAllText(Path.Combine(folder, Constants.WebConfig), webConfigContent);
            return new IISApp { InstanceName = name, Path = folder };
        }

        private static CleanupParameters Params(params IISApp[] apps) => new CleanupParameters { Apps = apps };

        private static string? GetSetting(IISApp app, string key) =>
            XDocument.Load(Path.Combine(app.Path, Constants.WebConfig))
                .Descendants("appSettings").Single()
                .Elements("add").SingleOrDefault(e => (string?)e.Attribute("key") == key)
                ?.Attribute("value")?.Value;

        private static string? GetSessionTimeout(IISApp app) =>
            XDocument.Load(Path.Combine(app.Path, Constants.WebConfig))
                .Descendants("sessionState").Single().Attribute("timeout")?.Value;

        private const string WithoutSettings = "<configuration><appSettings /></configuration>";

        [TestMethod]
        public void EnableLegacyUI_KeyMissing_AddsKeyWithTrue()
        {
            var app = CreateApp("App", WithoutSettings);

            _manager.EnableLegacyUI(Params(app));

            Assert.AreEqual("true", GetSetting(app, "EnableLegacyUI"));
            Assert.Contains("Successfully enabled Legacy UI for: App", _progress.Messages);
        }

        [TestMethod]
        public void EnableLegacyUI_KeyExistsWithFalse_UpdatesInPlaceWithoutDuplicating()
        {
            var app = CreateApp("App", "<configuration><appSettings><add key=\"EnableLegacyUI\" value=\"false\" /></appSettings></configuration>");

            _manager.EnableLegacyUI(Params(app));

            var doc = XDocument.Load(Path.Combine(app.Path, Constants.WebConfig));
            Assert.AreEqual(1, doc.Descendants("add").Count());
            Assert.AreEqual("true", GetSetting(app, "EnableLegacyUI"));
        }

        [TestMethod]
        public void EnableLegacyUI_PreservesOtherSettings()
        {
            var app = CreateApp("App", "<configuration><appSettings><add key=\"Other\" value=\"x\" /></appSettings></configuration>");

            _manager.EnableLegacyUI(Params(app));

            Assert.AreEqual("x", GetSetting(app, "Other"));
            Assert.AreEqual("true", GetSetting(app, "EnableLegacyUI"));
        }

        [TestMethod]
        public void EnableLegacyUI_NoAppSettingsSection_LeavesFileUntouched()
        {
            const string content = "<configuration><system.web /></configuration>";
            var app = CreateApp("App", content);
            var path = Path.Combine(app.Path, Constants.WebConfig);

            _manager.EnableLegacyUI(Params(app));

            Assert.AreEqual(content, File.ReadAllText(path));
            Assert.IsEmpty(_progress.Messages.Where(m => m.StartsWith("Successfully")).ToList());
        }

        [TestMethod]
        public void EnableLegacyUI_MissingWebConfig_IsSkipped()
        {
            var folder = _temp.CreateSubDirectory("NoConfig");
            var app = new IISApp { InstanceName = "NoConfig", Path = folder };

            _manager.EnableLegacyUI(Params(app));

            Assert.IsEmpty(_progress);
        }

        [TestMethod]
        public void EnableLegacyUI_MissingOrEmptyPath_IsSkipped()
        {
            var apps = new[]
            {
                new IISApp { InstanceName = "Empty", Path = string.Empty },
                new IISApp { InstanceName = "Missing", Path = Path.Combine(_temp.Path, "DoesNotExist") },
            };

            _manager.EnableLegacyUI(Params(apps));

            Assert.IsEmpty(_progress);
        }

        [TestMethod]
        public void EnableLegacyUI_MultipleApps_UpdatesAllAndReportsProgressCounter()
        {
            var first = CreateApp("First", WithoutSettings);
            var second = CreateApp("Second", WithoutSettings);

            _manager.EnableLegacyUI(Params(first, second));

            Assert.AreEqual("true", GetSetting(first, "EnableLegacyUI"));
            Assert.AreEqual("true", GetSetting(second, "EnableLegacyUI"));
            Assert.Contains("Enabling Legacy UI 1/2 for: First", _progress.Messages);
            Assert.Contains("Enabling Legacy UI 2/2 for: Second", _progress.Messages);
        }

        [TestMethod]
        public void EnableLegacyUI_ParameterlessConstructor_DoesNotThrow()
        {
            var app = CreateApp("App", WithoutSettings);

            new WebConfigManager().EnableLegacyUI(Params(app));

            Assert.AreEqual("true", GetSetting(app, "EnableLegacyUI"));
        }

        [TestMethod]
        public void EnableModernUISwitch_KeyMissing_AddsKeyWithTrue()
        {
            var app = CreateApp("App", WithoutSettings);

            _manager.EnableModernUISwitch(Params(app));

            Assert.AreEqual("true", GetSetting(app, "EnableSiteMapSwitchUI"));
            Assert.Contains("Successfully enabled Modern UI switch for: App", _progress.Messages);
        }

        [TestMethod]
        public void EnableModernUISwitch_KeyExistsWithFalse_UpdatesInPlace()
        {
            var app = CreateApp("App", "<configuration><appSettings><add key=\"EnableSiteMapSwitchUI\" value=\"false\" /></appSettings></configuration>");

            _manager.EnableModernUISwitch(Params(app));

            var doc = XDocument.Load(Path.Combine(app.Path, Constants.WebConfig));
            Assert.AreEqual(1, doc.Descendants("add").Count());
            Assert.AreEqual("true", GetSetting(app, "EnableSiteMapSwitchUI"));
        }

        [TestMethod]
        public void EnableModernUISwitch_DoesNotTouchLegacyUiKey()
        {
            var app = CreateApp("App", "<configuration><appSettings><add key=\"EnableLegacyUI\" value=\"false\" /></appSettings></configuration>");

            _manager.EnableModernUISwitch(Params(app));

            Assert.AreEqual("false", GetSetting(app, "EnableLegacyUI"));
        }

        [TestMethod]
        public void EnableModernUISwitch_MissingWebConfig_IsSkipped()
        {
            var app = new IISApp { InstanceName = "NoConfig", Path = _temp.CreateSubDirectory("NoConfig") };

            _manager.EnableModernUISwitch(Params(app));

            Assert.IsEmpty(_progress);
        }

        [TestMethod]
        public void ExtendSessionTimeout_DefaultsTo24Hours()
        {
            var app = CreateApp("App", "<configuration><system.web><sessionState timeout=\"20\" /></system.web></configuration>");

            _manager.ExtendSessionTimeout(Params(app));

            Assert.AreEqual("1440", GetSessionTimeout(app));
            Assert.Contains("Successfully extended session timeout for: App", _progress.Messages);
        }

        [TestMethod]
        public void ExtendSessionTimeout_CustomValue_IsWritten()
        {
            var app = CreateApp("App", "<configuration><system.web><sessionState timeout=\"20\" /></system.web></configuration>");

            _manager.ExtendSessionTimeout(Params(app), 90);

            Assert.AreEqual("90", GetSessionTimeout(app));
        }

        [TestMethod]
        public void ExtendSessionTimeout_NoSessionStateNode_LeavesFileUntouched()
        {
            const string content = "<configuration><appSettings /></configuration>";
            var app = CreateApp("App", content);

            _manager.ExtendSessionTimeout(Params(app));

            Assert.AreEqual(content, File.ReadAllText(Path.Combine(app.Path, Constants.WebConfig)));
            Assert.IsEmpty(_progress.Messages.Where(m => m.StartsWith("Successfully")).ToList());
        }

        [TestMethod]
        public void ExtendSessionTimeout_MissingFolder_IsSkipped()
        {
            var app = new IISApp { InstanceName = "Gone", Path = Path.Combine(_temp.Path, "Gone") };

            _manager.ExtendSessionTimeout(Params(app));

            Assert.IsEmpty(_progress);
        }
    }
}

using AcuTools.Models;
using AcuTools.Services.Azure;
using System.IO.Compression;
using System.Reflection;

namespace UnitTests
{
    [TestClass]
    public sealed class AzureDevOpsManagerTests
    {
        [TestMethod]
        public async Task Test()
        {
            AzureDevOpsParameters parameters = new AzureDevOpsParameters()
            {
                AzureDevOpsScope = Constants.AzureDevOpsScope,
                OrganizationUrl = Constants.OrganizationUrl,
                ProjectName = Constants.ProjectName,
                FlexPackagingDefinitionId = Constants.FlexPackagingDefinitionId,
                BranchName = Constants.BranchName
            };
            var manager = new AzureDevOpsManager(new Progress<string>(message => { }));
            await manager.GetBuildsAsync(parameters);
        }

        [TestMethod]
        public void IsValidZipFile_ValidArchive_ReturnsTrue()
        {
            var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.zip");
            try
            {
                using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
                {
                    using var entry = archive.CreateEntry("package.txt").Open();
                    entry.WriteByte(1);
                }

                Assert.IsTrue(IsValidZipFile(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void IsValidZipFile_CorruptArchive_ReturnsFalse()
        {
            var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.zip");
            try
            {
                File.WriteAllText(path, "not a zip file");

                Assert.IsFalse(IsValidZipFile(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void IsValidZipFile_EmptyArchive_ReturnsFalse()
        {
            var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.zip");
            try
            {
                using (ZipFile.Open(path, ZipArchiveMode.Create))
                {
                }

                Assert.IsFalse(IsValidZipFile(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static bool IsValidZipFile(string path)
        {
            var manager = new AzureDevOpsManager(new Progress<string>());
            var method = typeof(AzureDevOpsManager).GetMethod("IsValidZipFile", BindingFlags.Instance | BindingFlags.NonPublic)!;
            return (bool)method.Invoke(manager, new object[] { path })!;
        }
    }
}

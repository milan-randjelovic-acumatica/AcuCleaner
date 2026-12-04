using AcuCleaner.Models;
using AcuCleaner.Services.Azure;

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
                BranchName = Constants.BranchName,
                Limit = Constants.Limit
            };
            var manager = new AzureDevOpsManager(new Progress<string>(message => { }));
            await manager.GetBuildsAsync(parameters);
        }
    }
}

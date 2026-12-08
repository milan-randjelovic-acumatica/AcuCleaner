namespace AcuCleaner.Models
{
    public class Constants
    {
        public const string TemporaryAspFiles = "TemporaryAspFiles";
        public const string Snapshots = "Snapshots";
        public const string Customization = "Customization";
        public const string BackUp = "BackUp";
        public const string Sites = "Sites";
        public const string WebConfig = "Web.config";


        #region Azure DevOps Constants

        public const string OrganizationUrl = "https://dev.azure.com/cegid";
        public const string AzureDevOpsScope = "499b84ac-1321-427f-aa17-267ca6975798/.default";
        public const string ProjectName = "XRP Flex";
        public const int FlexPackagingDefinitionId = 535;
        public const string FlexPackagingDefinitionName = "xRPFlex-Packaging";
        public const string BranchName = "refs/heads/majors/26.1";
        public const string BranchPrefix = "refs/heads/";

        #endregion

        public static readonly List<string> ConnectionStrings = new List<string>()
        {
            @"Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=True;",
            @"Server=localhost;Integrated Security=true;TrustServerCertificate=True;",
        };
    }
}

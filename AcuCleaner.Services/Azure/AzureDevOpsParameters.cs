namespace AcuCleaner.Services.Azure
{
    public class AzureDevOpsParameters
    {
        public string OrganizationUrl { get; set; } = string.Empty;
        public string AzureDevOpsScope { get; set; } = string.Empty;
        public string ProjectName { get; set; } = string.Empty;
        public int FlexPackagingDefinitionId { get; set; } = 0;
        public string BranchName { get; set; } = string.Empty;
        public string ArtifactName { get; set; } = "xRPFlex";
        public string OutputFilePath { get; set; } = string.Empty;
    }
}

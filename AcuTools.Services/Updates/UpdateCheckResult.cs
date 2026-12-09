namespace AcuTools.Services.Updates
{
    public enum UpdateCheckStatus
    {
        LatestVersionUnknown,
        VersionsNotComparable,
        UpToDate,
        UpdateAvailable
    }

    public sealed class UpdateCheckResult
    {
        public UpdateCheckResult(UpdateCheckStatus status, string? latestTag, string? currentVersion)
        {
            Status = status;
            LatestTag = latestTag;
            CurrentVersion = currentVersion;
        }

        public UpdateCheckStatus Status { get; }

        public string? LatestTag { get; }

        public string? CurrentVersion { get; }
    }
}

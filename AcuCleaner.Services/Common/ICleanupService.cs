using AcuCleaner.Models;

namespace AcuCleaner.Services.Common
{
    public interface ICleanupService : IUtilityService
    {
        IEnumerable<IISApp> GetAllApps();
        IEnumerable<IISApp> GetAppsForCleanup(CleanupParameters cleanupParameters);
        void Cleanup(CleanupParameters cleanupParameters, CancellationToken cancellationToken = default);
    }
}

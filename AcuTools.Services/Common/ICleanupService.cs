using AcuTools.Models;

namespace AcuTools.Services.Common
{
    public interface ICleanupService : IUtilityService
    {
        IEnumerable<IISApp> GetAllApps();
        IEnumerable<IISApp> GetAppsForCleanup(CleanupParameters cleanupParameters);
        void Cleanup(CleanupParameters cleanupParameters, CancellationToken cancellationToken = default);
    }
}

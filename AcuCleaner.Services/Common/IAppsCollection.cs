using AcuCleaner.Models;

namespace AcuCleaner.Services.Common
{
    public interface IAppsCollection
    {
        IAppsCollection Filter();
        IAppsCollection OrderBy(Func<IISApp, object> keySelector);
        IAppsCollection AddRowNumbers();
        List<IISApp> ToList();
    }
}

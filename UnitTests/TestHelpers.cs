using AcuCleaner.Models;
using AcuCleaner.Services.Common;

namespace UnitTests
{
    /// <summary>Synchronous IProgress implementation so reports can be asserted immediately.</summary>
    internal sealed class ListProgress : IProgress<string>, IEnumerable<string>
    {
        public List<string> Messages { get; } = new List<string>();

        public void Report(string value) => Messages.Add(value);

        public IEnumerator<string> GetEnumerator() => Messages.GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    internal sealed class TempDirectory : IDisposable
    {
        public string Path { get; }

        public TempDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "AcuCleanerTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string CreateSubDirectory(params string[] segments)
        {
            var full = System.IO.Path.Combine(new[] { Path }.Concat(segments).ToArray());
            Directory.CreateDirectory(full);
            return full;
        }

        public void Dispose()
        {
            try
            {
                foreach (var file in Directory.GetFiles(Path, "*", SearchOption.AllDirectories))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }

                Directory.Delete(Path, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    internal sealed class FakeCleanupService : ICleanupService
    {
        private readonly IEnumerable<IISApp> _appsForCleanup;

        public FakeCleanupService(params IISApp[] appsForCleanup)
        {
            _appsForCleanup = appsForCleanup;
        }

        public List<CleanupParameters> GetAppsForCleanupCalls { get; } = new List<CleanupParameters>();
        public List<CleanupParameters> CleanupCalls { get; } = new List<CleanupParameters>();
        public Action? OnCleanup { get; set; }

        public IEnumerable<IISApp> GetAllApps() => _appsForCleanup;

        public IEnumerable<IISApp> GetAppsForCleanup(CleanupParameters cleanupParameters)
        {
            GetAppsForCleanupCalls.Add(cleanupParameters);
            return _appsForCleanup;
        }

        public void Cleanup(CleanupParameters cleanupParameters, CancellationToken cancellationToken = default)
        {
            CleanupCalls.Add(cleanupParameters);
            OnCleanup?.Invoke();
        }
    }
}

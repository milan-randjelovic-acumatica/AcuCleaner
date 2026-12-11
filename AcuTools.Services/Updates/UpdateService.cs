using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace AcuTools.Services.Updates
{
    public sealed class UpdateService
    {
        public const string ReleasesPageUrl = "https://github.com/milan-randjelovic-acumatica/AcuTools/releases/";
        public const string LatestReleaseUrl = "https://github.com/milan-randjelovic-acumatica/AcuTools/releases/latest";
        public const string AssetName = "AcuTools.exe";
        public const string VsixAssetName = "AcuToolsVSExtension.vsix";
        private const string TagMarker = "/releases/tag/";
        private const string NewFileSuffix = ".new";
        private const string OldFileSuffix = ".old";

        public async Task<UpdateCheckResult> CheckForUpdatesAsync(string? currentVersion, CancellationToken cancellationToken = default)
        {
            var latestTag = await GetLatestTagAsync(cancellationToken).ConfigureAwait(false);
            if (latestTag == null)
                return new UpdateCheckResult(UpdateCheckStatus.LatestVersionUnknown, null, currentVersion);

            if (!TryParseVersion(latestTag, out var latest) || !TryParseVersion(currentVersion, out var current))
                return new UpdateCheckResult(UpdateCheckStatus.VersionsNotComparable, latestTag, currentVersion);

            var status = latest <= current ? UpdateCheckStatus.UpToDate : UpdateCheckStatus.UpdateAvailable;
            return new UpdateCheckResult(status, latestTag, currentVersion);
        }

        // The releases/latest page redirects to releases/tag/<tag>; reading the redirect avoids the rate-limited REST API.
        public async Task<string?> GetLatestTagAsync(CancellationToken cancellationToken)
        {
#if NETFRAMEWORK
            // .NET Framework 4.7.2 does not enable TLS 1.2 by default, which GitHub requires.
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
#endif
            Uri? location;
            using (var handler = new HttpClientHandler { AllowAutoRedirect = false })
            using (var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) })
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("AcuTools");
                using (var response = await client.GetAsync(LatestReleaseUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
                {
                    location = response.Headers.Location;
                    if (location != null && !location.IsAbsoluteUri)
                        location = new Uri(new Uri(LatestReleaseUrl), location);
                }
            }

            var path = location?.AbsolutePath;
            if (path == null)
                return null;

            var markerIndex = path.IndexOf(TagMarker, StringComparison.OrdinalIgnoreCase);
            if (markerIndex < 0)
                return null;

            var tag = Uri.UnescapeDataString(path.Substring(markerIndex + TagMarker.Length)).Trim('/');
            return tag.Length == 0 ? null : tag;
        }

        /// <summary>
        /// Downloads the release asset for <paramref name="tag"/> and replaces <paramref name="targetPath"/> with it.
        /// A running executable cannot be overwritten but can be renamed, so the current file is moved to <c>.old</c> first.
        /// </summary>
        public async Task DownloadAndInstallAsync(string tag, string targetPath, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
        {
#if NETFRAMEWORK
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
#endif
            var newPath = targetPath + NewFileSuffix;
            var oldPath = targetPath + OldFileSuffix;
            var assetUrl = $"{ReleasesPageUrl}download/{Uri.EscapeDataString(tag)}/{AssetName}";

            try
            {
                await DownloadAssetAsync(tag, AssetName, newPath, progress, cancellationToken).ConfigureAwait(false);

                progress?.Report("Installing update...");
                if (!LooksLikeExecutable(newPath))
                    throw new InvalidDataException($"The downloaded file is not a valid executable ({assetUrl}).");

                if (File.Exists(oldPath))
                    File.Delete(oldPath);

                File.Move(targetPath, oldPath);
                try
                {
                    File.Move(newPath, targetPath);
                }
                catch
                {
                    File.Move(oldPath, targetPath);
                    throw;
                }
            }
            finally
            {
                TryDelete(newPath);
            }
        }

        /// <summary>Downloads the Visual Studio extension package of the release to a temp folder and returns its path.</summary>
        public async Task<string> DownloadVsixAsync(string tag, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
        {
#if NETFRAMEWORK
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
#endif
            var folder = Path.Combine(Path.GetTempPath(), "AcuTools");
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, $"AcuToolsVSExtension-{tag}.vsix");

            try
            {
                await DownloadAssetAsync(tag, VsixAssetName, path, progress, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                TryDelete(path);
                throw;
            }

            return path;
        }

        /// <summary>Opens a downloaded .vsix with the Visual Studio extension installer, which asks to close Visual Studio.</summary>
        public void StartVsixInstaller(string vsixPath)
            => Process.Start(new ProcessStartInfo(vsixPath) { UseShellExecute = true });

        private async Task DownloadAssetAsync(string tag, string assetName, string destinationPath, IProgress<string>? progress, CancellationToken cancellationToken)
        {
            var assetUrl = $"{ReleasesPageUrl}download/{Uri.EscapeDataString(tag)}/{assetName}";
            progress?.Report($"Downloading AcuTools {tag}...");

            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("AcuTools");
            using var response = await client.GetAsync(assetUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            var total = response.Content.Headers.ContentLength;
            using var source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using var destination = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);

            var buffer = new byte[81920];
            long received = 0;
            var lastPercent = -1;
            int read;
            while ((read = await source.ReadAsync(buffer, 0, buffer.Length, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await destination.WriteAsync(buffer, 0, read, cancellationToken).ConfigureAwait(false);
                received += read;

                if (progress == null)
                    continue;

                var receivedMb = received / 1048576.0;
                if (total is > 0)
                {
                    var percent = (int)(received * 100 / total.Value);
                    if (percent == lastPercent)
                        continue;

                    lastPercent = percent;
                    progress.Report($"Downloading AcuTools {tag}: {receivedMb:F1} / {total.Value / 1048576.0:F1} MB ({percent}%)");
                }
                else if ((int)receivedMb != lastPercent)
                {
                    lastPercent = (int)receivedMb;
                    progress.Report($"Downloading AcuTools {tag}: {receivedMb:F1} MB");
                }
            }
        }

        /// <summary>Starts the installed executable.</summary>
        public void StartInstalled(string targetPath)
        {
            Process.Start(new ProcessStartInfo(targetPath)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(targetPath) ?? string.Empty,
            });
        }

        /// <summary>Removes the previous version left behind by an earlier update. Safe to call on every startup.</summary>
        public void CleanupPreviousVersion(string targetPath) => TryDelete(targetPath + OldFileSuffix);

        private static bool LooksLikeExecutable(string path)
        {
            using var stream = File.OpenRead(path);
            return stream.Length > 2 && stream.ReadByte() == 'M' && stream.ReadByte() == 'Z';
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // Still in use (the previous version may still be shutting down); it is removed on a later startup.
            }
        }

        public bool TryParseVersion(string? text, out Version version)
        {
            version = new Version();
            if (string.IsNullOrWhiteSpace(text))
                return false;

            var match = Regex.Match(text, @"\d+(\.\d+){0,3}");
            if (!match.Success || !Version.TryParse(match.Value, out var parsed))
                return false;

            // Normalize so that "1.2" and "1.2.0.0" compare equal.
            version = new Version(parsed.Major, parsed.Minor, Math.Max(parsed.Build, 0), Math.Max(parsed.Revision, 0));
            return true;
        }
    }
}

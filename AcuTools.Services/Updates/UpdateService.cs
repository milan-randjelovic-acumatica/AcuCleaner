using System.Net.Http;
using System.Text.RegularExpressions;

namespace AcuTools.Services.Updates
{
    public sealed class UpdateService
    {
        public const string ReleasesPageUrl = "https://github.com/milan-randjelovic-acumatica/AcuTools/releases/";
        public const string LatestReleaseUrl = "https://github.com/milan-randjelovic-acumatica/AcuTools/releases/latest";
        private const string TagMarker = "/releases/tag/";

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

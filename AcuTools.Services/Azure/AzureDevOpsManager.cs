using Azure.Core;
using Azure.Identity;
using Microsoft.TeamFoundation.Build.WebApi;
using Microsoft.TeamFoundation.Core.WebApi;
using Microsoft.TeamFoundation.SourceControl.WebApi;
using Microsoft.VisualStudio.Services.Client;
using Microsoft.VisualStudio.Services.WebApi;
using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;


namespace AcuTools.Services.Azure
{
    public enum PackageDownloadResult
    {
        Succeeded,
        Canceled,
        Failed,
        Corrupted,
    }

    public enum PackageInstallResult
    {
        Started,
        Canceled,
        InstallerNotFound,
        Failed,
    }

    public class AzureDevOpsManager
    {
        private readonly IProgress<string>? _progressHandler;
        private AzureCliCredential? _azureCliCredential;
        private readonly AzureCliInstaller _azureCliInstaller = new AzureCliInstaller();
        public Func<bool>? ConfirmCliInstall { get; set; }

        public AzureDevOpsManager(IProgress<string> progressHandler)
        {
            _progressHandler = progressHandler;
        }

        public Task EnsureAzureCliInstalledAsync(CancellationToken cancellationToken = default)
            => _azureCliInstaller.EnsureInstalledAsync(_progressHandler, ConfirmCliInstall, cancellationToken);

        public async Task EnsureAzureCliAuthenticatedAsync(AzureDevOpsParameters parameters, CancellationToken cancellationToken = default)
        {
            await EnsureAzureCliInstalledAsync(cancellationToken);

            _azureCliCredential ??= new AzureCliCredential();
            var request = new TokenRequestContext(new[] { parameters.AzureDevOpsScope });
            try
            {
                await _azureCliCredential.GetTokenAsync(request, cancellationToken);
            }
            catch (Exception ex) when (ex is CredentialUnavailableException || ex is AuthenticationFailedException)
            {
                await _azureCliInstaller.LoginAsync(cancellationToken);
                _azureCliCredential = new AzureCliCredential();
                await _azureCliCredential.GetTokenAsync(request, cancellationToken);
            }
        }

        private async Task<AccessToken> GetAccessToken(AzureDevOpsParameters parameters, CancellationToken cancellationToken = default)
        {
            AccessToken result = default;

            try
            {
                await EnsureAzureCliAuthenticatedAsync(parameters, cancellationToken);

                result = await _azureCliCredential!.GetTokenAsync(new TokenRequestContext(new[] { parameters.AzureDevOpsScope }), cancellationToken);
            }
            catch (Exception ex)
            {
                _progressHandler?.Report($"Failed to get access token: {ex.Message}");
                throw;
            }

            return result;
        }

        private async Task<T> GetClientAsync<T>(AzureDevOpsParameters parameters, CancellationToken cancellationToken = default)
            where T : IVssHttpClient
        {
            T result;

            try
            {
                var token = await GetAccessToken(parameters, cancellationToken);

                var connection = new VssConnection(
                  new Uri(parameters.OrganizationUrl),
                  new VssAadCredential(new VssAadToken("Bearer", token.Token)),
                  new VssClientHttpRequestSettings()
                  {
                      SendTimeout = TimeSpan.FromMinutes(30),
                  });

                result = connection.GetClient<T>();
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _progressHandler?.Report($"Failed to create http client: {ex.Message}");
                throw;
            }

            return result;
        }

        public async Task<List<Build>> GetBuildsAsync(AzureDevOpsParameters parameters)
        {
            var buildClient = await GetClientAsync<BuildHttpClient>(parameters);

            var builds = await buildClient.GetBuildsAsync(parameters.ProjectName,
                definitions: new List<int> { parameters.FlexPackagingDefinitionId },
                branchName: parameters.BranchName);

            return builds;
        }

        /// <summary>
        /// Lists all projects of the organization.
        /// </summary>
        public async Task<List<string>> GetProjectsAsync(AzureDevOpsParameters parameters, CancellationToken cancellationToken = default)
        {
            try
            {
                var projectClient = await GetClientAsync<ProjectHttpClient>(parameters, cancellationToken);
                var projects = await projectClient.GetProjects(ProjectState.WellFormed);
                return projects
                    .Select(p => p.Name)
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _progressHandler?.Report($"Failed to list projects: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Lists all build definitions of the project.
        /// </summary>
        public async Task<List<AzureDevOpsDefinition>> GetDefinitionsAsync(AzureDevOpsParameters parameters, CancellationToken cancellationToken = default)
        {
            try
            {
                var buildClient = await GetClientAsync<BuildHttpClient>(parameters, cancellationToken);
                var references = await buildClient.GetDefinitionsAsync(parameters.ProjectName, cancellationToken: cancellationToken);

                return references
                    .Select(d => new AzureDevOpsDefinition(d.Id, d.Name))
                    .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _progressHandler?.Report($"Failed to list definitions: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Lists all branches of the repository used by the packaging build definition.
        /// </summary>
        public async Task<List<string>> GetBranchesAsync(AzureDevOpsParameters parameters, CancellationToken cancellationToken = default)
        {
            try
            {
                var buildClient = await GetClientAsync<BuildHttpClient>(parameters, cancellationToken);
                var gitClient = await GetClientAsync<GitHttpClient>(parameters, cancellationToken);

                var definition = await buildClient.GetDefinitionAsync(parameters.ProjectName, parameters.FlexPackagingDefinitionId, cancellationToken: cancellationToken);
                if (!Guid.TryParse(definition?.Repository?.Id, out var repositoryId))
                {
                    throw new InvalidOperationException("The build definition is not linked to an Azure Repos Git repository.");
                }

                var refs = await gitClient.GetRefsAsync(repositoryId, filter: "heads/", cancellationToken: cancellationToken);

                return refs
                    .Select(r => r.Name)
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _progressHandler?.Report($"Failed to list branches: {ex.Message}");
                throw;
            }
        }

        public async Task<PackageDownloadResult> DownloadPackageAsync(AzureDevOpsParameters parameters, Build build, CancellationToken cancellationToken = default)
        {
            string? outputFilePath = null;

            try
            {
                var token = await GetAccessToken(parameters, cancellationToken);
                var buildClient = await GetClientAsync<BuildHttpClient>(parameters, cancellationToken);

                // GetArtifactContentZipAsync answers with a 302 redirect that the VSS client reports as an error,
                // so download from the artifact's DownloadUrl with a regular HttpClient (which follows redirects).
                var artifact = await buildClient.GetArtifactAsync(parameters.ProjectName, build.Id, parameters.ArtifactName, cancellationToken: cancellationToken);
                var downloadUrl = artifact?.Resource?.DownloadUrl;
                if (string.IsNullOrEmpty(downloadUrl))
                {
                    throw new InvalidOperationException($"Artifact '{parameters.ArtifactName}' has no download URL.");
                }

                outputFilePath = ResolveOutputFilePath(parameters, build);

                using (var httpClient = new HttpClient() { Timeout = TimeSpan.FromMinutes(30) })
                using (var request = new HttpRequestMessage(HttpMethod.Get, downloadUrl))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);

                    using (var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
                    {
                        response.EnsureSuccessStatusCode();

                        var totalBytes = response.Content.Headers.ContentLength;

                        using (var artifactStream = await response.Content.ReadAsStreamAsync())
                        using (var fileStream = new FileStream(outputFilePath, FileMode.Create, FileAccess.Write))
                        {
                            var buffer = new byte[81920];
                            long receivedBytes = 0;
                            var lastReported = -1;
                            int read;
                            while ((read = await artifactStream.ReadAsync(buffer, 0, buffer.Length, cancellationToken)) > 0)
                            {
                                await fileStream.WriteAsync(buffer, 0, read, cancellationToken);
                                receivedBytes += read;

                                var receivedMb = receivedBytes / 1048576.0;
                                if (totalBytes is > 0)
                                {
                                    var percent = (int)(receivedBytes * 100 / totalBytes.Value);
                                    if (percent == lastReported)
                                        continue;

                                    lastReported = percent;
                                    _progressHandler?.Report($"Downloading package {build.BuildNumber}: {receivedMb:F1} / {totalBytes.Value / 1048576.0:F1} MB ({percent}%)");
                                }
                                else if ((int)receivedMb != lastReported)
                                {
                                    // The server did not announce a size, so only the downloaded amount can be shown.
                                    lastReported = (int)receivedMb;
                                    _progressHandler?.Report($"Downloading package {build.BuildNumber}: {receivedMb:F1} MB");
                                }
                            }
                        }
                    }
                }

                _progressHandler?.Report("Validating the downloaded package...");
                var validationError = await Task.Run(() => ValidateZip(outputFilePath, cancellationToken), cancellationToken);
                if (validationError != null)
                {
                    DeletePartialFile(outputFilePath);
                    _progressHandler?.Report($"The downloaded package is corrupted and was removed: {validationError}");
                    return PackageDownloadResult.Corrupted;
                }

                _progressHandler?.Report($"Package downloaded successfully to {outputFilePath}");
                return PackageDownloadResult.Succeeded;
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                DeletePartialFile(outputFilePath);
                _progressHandler?.Report("Download canceled.");
                return PackageDownloadResult.Canceled;
            }
            catch (Exception exception)
            {
                _progressHandler?.Report($"Failed to download package: {exception.Message}");
                return PackageDownloadResult.Failed;
            }
        }

        /// <summary>
        /// The folder the package is extracted to: a folder named after the zip file next to it.
        /// </summary>
        public static string GetExtractFolderPath(string packageFilePath)
            => Path.Combine(Path.GetDirectoryName(packageFilePath)!, Path.GetFileNameWithoutExtension(packageFilePath));

        /// <summary>
        /// Deletes the downloaded package together with the folder it was extracted to. Returns true when everything was removed.
        /// </summary>
        public bool RemovePackage(string packageFilePath)
        {
            try
            {
                var extractPath = GetExtractFolderPath(packageFilePath);
                foreach (var folder in new[] { extractPath, extractPath + ".extracting" })
                {
                    if (Directory.Exists(folder))
                    {
                        Directory.Delete(folder, true);
                    }
                }

                if (File.Exists(packageFilePath))
                {
                    File.Delete(packageFilePath);
                }

                _progressHandler?.Report($"Package removed: {packageFilePath}");
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _progressHandler?.Report($"Failed to remove package: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Starts the installer of the downloaded package. The package is extracted to a folder named after it next to the zip file,
        /// unless <paramref name="reuseExtracted"/> is set and that folder already contains an installer, in which case it is used as is.
        /// The installer is not waited for; it is started through the shell so that it can ask for elevation.
        /// </summary>
        public async Task<PackageInstallResult> InstallPackageAsync(string packageFilePath, bool reuseExtracted = false, CancellationToken cancellationToken = default)
        {
            try
            {
                var extractPath = GetExtractFolderPath(packageFilePath);

                var installerPath = reuseExtracted && Directory.Exists(extractPath) ? FindInstaller(extractPath) : null;
                if (installerPath != null)
                {
                    _progressHandler?.Report($"Using the already extracted package in {extractPath}");
                }
                else
                {
                    _progressHandler?.Report("Extracting the package...");
                    await Task.Run(() =>
                    {
                        if (Directory.Exists(extractPath))
                        {
                            Directory.Delete(extractPath, true);
                        }

                        try
                        {
                            ZipFile.ExtractToDirectory(packageFilePath, extractPath);
                        }
                        catch
                        {
                            // Don't leave a partial extraction behind that could later be mistaken for a complete one.
                            try
                            {
                                if (Directory.Exists(extractPath))
                                {
                                    Directory.Delete(extractPath, true);
                                }
                            }
                            catch
                            {
                            }

                            throw;
                        }
                    }, cancellationToken);

                    installerPath = FindInstaller(extractPath);
                }

                if (installerPath == null)
                {
                    _progressHandler?.Report($"Installer not found.");
                    return PackageInstallResult.InstallerNotFound;
                }

                System.Diagnostics.Process.Start(new ProcessStartInfo(installerPath)
                {
                    UseShellExecute = true,
                    WorkingDirectory = Path.GetDirectoryName(installerPath)!,
                });

                return PackageInstallResult.Started;
            }
            catch (OperationCanceledException)
            {
                _progressHandler?.Report("Installation canceled.");
                return PackageInstallResult.Canceled;
            }
            catch (Exception exception)
            {
                _progressHandler?.Report($"Failed to install package: {exception.Message}");
                return PackageInstallResult.Failed;
            }
        }

        private static string? FindInstaller(string folder)
        {
            var installerPath = Path.Combine(folder, "xRPFlex", "Acumatica ERP", "Data", "ac.exe");
            return File.Exists(installerPath) ? installerPath : null;
        }

        /// <summary>
        /// Opens the archive and decompresses every entry. Returns null when the zip is valid, otherwise the reason it is not.
        /// </summary>
        private static string? ValidateZip(string path, CancellationToken cancellationToken)
        {
            try
            {
                using (var archive = ZipFile.OpenRead(path))
                {
                    if (archive.Entries.Count == 0)
                    {
                        return "the archive is empty.";
                    }

                    var buffer = new byte[81920];
                    foreach (var entry in archive.Entries)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        using (var entryStream = entry.Open())
                        {
                            long total = 0;
                            int read;
                            while ((read = entryStream.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                total += read;
                            }

                            if (total != entry.Length)
                            {
                                return $"entry '{entry.FullName}' has an unexpected size.";
                            }
                        }
                    }
                }

                return null;
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is IOException || ex is NotSupportedException)
            {
                return ex.Message;
            }
        }

        private void DeletePartialFile(string? path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        /// <summary>
        /// Returns the path of the package of the build in the output folder when it has already been downloaded, otherwise null.
        /// </summary>
        public string? GetDownloadedPackagePath(AzureDevOpsParameters parameters, Build build)
            => GetDownloadedPackagePath(parameters.OutputFilePath, build);

        public static string? GetDownloadedPackagePath(string outputFilePath, Build build)
        {
            if (string.IsNullOrWhiteSpace(outputFilePath) || string.IsNullOrEmpty(build.BuildNumber))
            {
                return null;
            }

            try
            {
                var path = BuildPackagePath(outputFilePath, build);
                return File.Exists(path) ? path : null;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is NotSupportedException)
            {
                return null;
            }
        }

        public string GetOutputFilePath(AzureDevOpsParameters parameters, Build build)
            => BuildPackagePath(parameters.OutputFilePath, build);

        private static string BuildPackagePath(string path, Build build)
        {
            if (Directory.Exists(path) || string.IsNullOrEmpty(Path.GetExtension(path)))
            {
                var fileName = string.Concat(build.BuildNumber.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
                return Path.Combine(path, $"{fileName}.zip");
            }

            return path;
        }

        public string ResolveOutputFilePath(AzureDevOpsParameters parameters, Build build)
        {
            var path = GetOutputFilePath(parameters, build);

            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            return path;
        }
    }
}

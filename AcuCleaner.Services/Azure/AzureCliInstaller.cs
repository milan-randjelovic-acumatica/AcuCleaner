using System.Diagnostics;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace AcuCleaner.Services.Azure
{
    internal sealed class AzureCliInstaller
    {
        private const string InstallerUrl = "https://aka.ms/installazurecliwindowsx64";
        private const string MicrosoftSubject = "CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US";
        private readonly SemaphoreSlim _installLock = new SemaphoreSlim(1, 1);
        private readonly HttpClient _httpClient = CreateHttpClient();
        private readonly Guid _winTrustActionGenericVerifyV2 = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");

        private static HttpClient CreateHttpClient()
        {
#if NETFRAMEWORK
            // .NET Framework 4.7.2 does not enable TLS 1.2 by default, which the Microsoft download endpoints require.
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
#endif
            return new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        }

        public async Task EnsureInstalledAsync(IProgress<string>? progress, Func<bool>? confirmInstall, CancellationToken cancellationToken)
        {
            await _installLock.WaitAsync(cancellationToken);
            try
            {
                var existingCliDirectory = FindAzureCLIDirectory();
                if (existingCliDirectory != null)
                {
                    AddToProcessPath(existingCliDirectory);
                    return;
                }

                if (confirmInstall == null)
                    throw new InvalidOperationException("The host must confirm before Azure CLI can be installed.");
                if (!confirmInstall())
                    throw new OperationCanceledException("Azure CLI setup or sign-in was declined. Azure DevOps authentication was not started.");

                var installerPath = Path.Combine(Path.GetTempPath(), $"AzureCLI-{Guid.NewGuid():N}.msi");
                try
                {
                    progress?.Report("Downloading the official Azure CLI installer...");
                    using (var response = await _httpClient.GetAsync(InstallerUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
                    {
                        response.EnsureSuccessStatusCode();
                        if (response.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps)
                            throw new InvalidOperationException("The Azure CLI installer download did not use HTTPS.");

                        using (var installerStream = await response.Content.ReadAsStreamAsync())
                        using (var fileStream = new FileStream(installerPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            await installerStream.CopyToAsync(fileStream, 81920, cancellationToken);
                        }
                    }

                    //VerifyMicrosoftSignature(installerPath);
                    progress?.Report("Azure CLI is not installed. Approve the Windows installer prompt to continue.");
                    await InstallPackageAsync(installerPath, cancellationToken);

                    var cliDirectory = FindAzureCLIDirectory();
                    if (cliDirectory == null)
                        throw new InvalidOperationException("Azure CLI installation completed, but its executable could not be located. Install Azure CLI manually and try again.");

                    AddToProcessPath(cliDirectory);
                }
                finally
                {
                    if (File.Exists(installerPath))
                        File.Delete(installerPath);
                }
            }
            finally
            {
                _installLock.Release();
            }
        }

        public async Task LoginAsync(CancellationToken cancellationToken)
        {
            var cliDirectory = FindAzureCLIDirectory()
                ?? throw new InvalidOperationException("Azure CLI could not be located. Install it and try again.");
            var commandProcessor = Environment.GetEnvironmentVariable("ComSpec")
                ?? Path.Combine(Environment.SystemDirectory, "cmd.exe");
            var cliScript = Path.Combine(cliDirectory, "az.cmd");
            var startInfo = new ProcessStartInfo
            {
                FileName = commandProcessor,
                Arguments = $"/c \"\"{cliScript}\" login --allow-no-subscriptions\"",
                UseShellExecute = false,
                CreateNoWindow = false,
                WindowStyle = ProcessWindowStyle.Normal
            };

            cancellationToken.ThrowIfCancellationRequested();
            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Azure CLI sign-in could not be started.");
            await WaitForExitAsync(process, cancellationToken);
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"Azure CLI sign-in failed with exit code {process.ExitCode}.");
        }

        private async Task InstallPackageAsync(string installerPath, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var startInfo = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "msiexec.exe"),
                Arguments = $"/i \"{installerPath}\" /passive /norestart",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Normal
            };

            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Windows Installer could not be started.");
            await WaitForExitAsync(process, CancellationToken.None);
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"Azure CLI installation failed with Windows Installer exit code {process.ExitCode}.");
        }

        private static async Task WaitForExitAsync(Process process, CancellationToken cancellationToken)
        {
            var exited = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            process.EnableRaisingEvents = true;
            process.Exited += (_, _) => exited.TrySetResult(true);
            if (process.HasExited)
                exited.TrySetResult(true);

            using (cancellationToken.Register(() => exited.TrySetCanceled(cancellationToken)))
            {
                await exited.Task;
            }
        }

        private void VerifyMicrosoftSignature(string installerPath)
        {
            #if NET9_0_OR_GREATER
                        using var certificate = X509CertificateLoader.LoadCertificateFromFile(installerPath);
            #else
                        using var certificate = new X509Certificate2(installerPath);
            #endif
            if (!string.Equals(certificate.Subject, MicrosoftSubject, StringComparison.OrdinalIgnoreCase) || !HasValidAuthenticodeSignature(installerPath))
                throw new InvalidOperationException("The downloaded Azure CLI installer does not have a valid Microsoft signature and will not be run.");
        }

        private bool HasValidAuthenticodeSignature(string filePath)
        {
            var filePathPointer = Marshal.StringToHGlobalUni(filePath);
            var fileInfo = new WinTrustFileInfo
            {
                Size = (uint)Marshal.SizeOf<WinTrustFileInfo>(),
                FilePath = filePathPointer
            };
            var fileInfoPointer = Marshal.AllocHGlobal(Marshal.SizeOf<WinTrustFileInfo>());
            Marshal.StructureToPtr(fileInfo, fileInfoPointer, false);

            try
            {
                var trustData = new WinTrustData
                {
                    Size = (uint)Marshal.SizeOf<WinTrustData>(),
                    UiChoice = 2,
                    RevocationChecks = 1,
                    UnionChoice = 1,
                    FileInfo = fileInfoPointer,
                    StateAction = 1,
                    ProviderFlags = 0x00000040
                };

                var result = WinVerifyTrust(IntPtr.Zero, _winTrustActionGenericVerifyV2, ref trustData);
                trustData.StateAction = 2;
                WinVerifyTrust(IntPtr.Zero, _winTrustActionGenericVerifyV2, ref trustData);
                return result == 0;
            }
            finally
            {
                Marshal.DestroyStructure<WinTrustFileInfo>(fileInfoPointer);
                Marshal.FreeHGlobal(fileInfoPointer);
                Marshal.FreeHGlobal(filePathPointer);
            }
        }

        private string? FindAzureCLIDirectory()
        {
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var candidates = new[]
            {
                Path.Combine(programFiles, "Microsoft SDKs", "Azure", "CLI2", "wbin"),
                Path.Combine(programFilesX86, "Microsoft SDKs", "Azure", "CLI2", "wbin"),
                Path.Combine(localAppData, "Programs", "Azure CLI", "wbin")
            };

            return candidates.FirstOrDefault(directory => File.Exists(Path.Combine(directory, "az.cmd")));
        }

        private void AddToProcessPath(string directory)
        {
            var currentPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            var remainingEntries = currentPath.Split(new[] { Path.PathSeparator }, StringSplitOptions.RemoveEmptyEntries)
                .Where(entry => !string.Equals(entry.Trim('"'), directory, StringComparison.OrdinalIgnoreCase));
            Environment.SetEnvironmentVariable("PATH", directory + Path.PathSeparator + string.Join(Path.PathSeparator.ToString(), remainingEntries));
        }

        [DllImport("wintrust.dll", ExactSpelling = true, PreserveSig = true)]
        private static extern int WinVerifyTrust(IntPtr windowHandle, [MarshalAs(UnmanagedType.LPStruct)] Guid actionId, ref WinTrustData trustData);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WinTrustFileInfo
        {
            public uint Size;
            public IntPtr FilePath;
            public IntPtr FileHandle;
            public IntPtr KnownSubject;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WinTrustData
        {
            public uint Size;
            public IntPtr PolicyCallbackData;
            public IntPtr SipClientData;
            public uint UiChoice;
            public uint RevocationChecks;
            public uint UnionChoice;
            public IntPtr FileInfo;
            public uint StateAction;
            public IntPtr StateData;
            public IntPtr UrlReference;
            public uint ProviderFlags;
            public uint UiContext;
        }
    }
}

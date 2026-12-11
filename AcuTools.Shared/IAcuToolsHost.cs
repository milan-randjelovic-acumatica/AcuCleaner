using System.Reflection;

namespace AcuTools.Shared
{
    /// <summary>
    /// Host-specific operations required by <see cref="AcuToolsView"/>.
    /// </summary>
    public interface IAcuToolsHost
    {
        /// <summary>The path of the file whose file version is shown in the About dialog and used for update checks.</summary>
        string HostFilePath { get; }

        /// <summary>
        /// The executable that can be replaced in place when an update is confirmed, or <c>null</c> when the host
        /// cannot update itself (the release's .vsix is then downloaded and opened with the extension installer).
        /// </summary>
        string? SelfUpdatePath { get; }

        /// <summary>Shows a Yes/No warning prompt and returns <c>true</c> when the user confirms.</summary>
        bool Confirm(string message, string title);

        /// <summary>Shows an informational message.</summary>
        void ShowMessage(string message, string title);

        /// <summary>Closes the window or tool window that hosts the view.</summary>
        void Close();
    }
}

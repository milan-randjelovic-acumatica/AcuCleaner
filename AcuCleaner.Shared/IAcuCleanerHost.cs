using System.Reflection;

namespace AcuCleaner.Shared
{
    /// <summary>
    /// Host-specific operations required by <see cref="AcuCleanerView"/>.
    /// </summary>
    public interface IAcuCleanerHost
    {
        /// <summary>The assembly whose file version is shown in the About dialog.</summary>
        Assembly HostAssembly { get; }

        /// <summary>Shows a Yes/No warning prompt and returns <c>true</c> when the user confirms.</summary>
        bool Confirm(string message, string title);

        /// <summary>Shows an informational message.</summary>
        void ShowMessage(string message, string title);

        /// <summary>Closes the window or tool window that hosts the view.</summary>
        void Close();
    }
}

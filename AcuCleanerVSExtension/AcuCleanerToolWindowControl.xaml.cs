using AcuCleaner.Shared;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using System.Reflection;
using System.Windows.Controls;

namespace AcuCleanerVSExtension
{
    /// <summary>
    /// The WPF content hosted inside the AcuCleaner tool window.
    /// Wraps the <see cref="AcuCleanerView"/> shared with the standalone AcuCleaner WPF application.
    /// </summary>
    public partial class AcuCleanerToolWindowControl : UserControl, IAcuCleanerHost
    {
        public AcuCleanerToolWindowControl()
        {
            InitializeComponent();
            view.Host = this;
        }

        public Assembly HostAssembly => Assembly.GetExecutingAssembly();

        public bool Confirm(string message, string title)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return ShowMessageBox(message, title, OLEMSGBUTTON.OLEMSGBUTTON_YESNO, OLEMSGICON.OLEMSGICON_WARNING)
                == VSConstants.MessageBoxResult.IDYES;
        }

        public void ShowMessage(string message, string title)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            ShowMessageBox(message, title, OLEMSGBUTTON.OLEMSGBUTTON_OK, OLEMSGICON.OLEMSGICON_INFO);
        }

        public void Close()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (AcuCleanerToolWindow.Package?.FindToolWindow(typeof(AcuCleanerToolWindow), 0, false) is ToolWindowPane pane
                && pane.Frame is IVsWindowFrame frame)
            {
                frame.CloseFrame((uint)__FRAMECLOSE.FRAMECLOSE_NoSave);
            }
        }

        private static VSConstants.MessageBoxResult ShowMessageBox(string message, string title, OLEMSGBUTTON buttons, OLEMSGICON icon)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            if (AcuCleanerToolWindow.Package == null)
                return VSConstants.MessageBoxResult.IDABORT;

            int result = VsShellUtilities.ShowMessageBox(
                AcuCleanerToolWindow.Package,
                message,
                title,
                icon,
                buttons,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_SECOND);

            return (VSConstants.MessageBoxResult)result;
        }
    }
}

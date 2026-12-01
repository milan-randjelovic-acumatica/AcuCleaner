using AcuCleaner.Shared;
using System.Reflection;
using System.Windows;
using System.Windows.Input;

namespace AcuCleanerWPF
{
    /// <summary>
    /// Main window of the standalone AcuCleaner WPF application.
    /// Hosts the <see cref="AcuCleanerView"/> shared with the Visual Studio extension.
    /// </summary>
    public partial class MainWindow : Window, IAcuCleanerHost
    {
        public MainWindow()
        {
            InitializeComponent();
            view.Host = this;
        }

        public Assembly HostAssembly => Assembly.GetExecutingAssembly();

        public bool Confirm(string message, string title)
        {
            var result = MessageBox.Show(
                this,
                message,
                title,
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);

            return result == MessageBoxResult.Yes;
        }

        public void ShowMessage(string message, string title)
            => MessageBox.Show(this, message, title, MessageBoxButton.OK, MessageBoxImage.Information);

        // Window-level shortcuts must work even when focus is outside the view.
        private void Window_KeyDown(object sender, KeyEventArgs e) => view.HandleKeyDown(sender, e);
    }
}

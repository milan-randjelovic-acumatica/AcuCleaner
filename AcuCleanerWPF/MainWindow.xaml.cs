using AcuCleaner.Shared;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AcuCleanerWPF
{
    /// <summary>
    /// Main window of the standalone AcuCleaner WPF application.
    /// Hosts the <see cref="AcuCleanerView"/> shared with the Visual Studio extension.
    /// </summary>
    public partial class MainWindow : Window, IAcuCleanerHost
    {
        private static readonly string[] ThemeNames = { "System", "Light", "Dark" };

        private static readonly string ThemeSettingPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AcuCleaner", "theme.txt");

        private readonly MenuItem _themeMenu = new() { Header = "Theme" };

        public MainWindow()
        {
            InitializeComponent();
            view.Host = this;

            BuildOptionsMenu();
            ApplyTheme(LoadTheme());
        }

        private void BuildOptionsMenu()
        {
            foreach (var name in ThemeNames)
            {
                var item = new MenuItem { Header = name, Tag = name, IsCheckable = true };
                item.Click += ThemeItem_Click;
                _themeMenu.Items.Add(item);
            }

            view.OptionsMenu.Items.Add(_themeMenu);
            view.OptionsMenu.Visibility = Visibility.Visible;
        }

        private void ThemeItem_Click(object sender, RoutedEventArgs e)
        {
            var name = (string)((MenuItem)sender).Tag;
            ApplyTheme(name);
            SaveTheme(name);
        }

        private void ApplyTheme(string name)
        {
            var mode = name switch
            {
                "Light" => ThemeMode.Light,
                "Dark" => ThemeMode.Dark,
                _ => ThemeMode.System,
            };

            Application.Current.ThemeMode = mode;
            ThemeMode = mode;

            foreach (MenuItem item in _themeMenu.Items)
                item.IsChecked = (string)item.Tag == name;
        }

        private static string LoadTheme()
        {
            try
            {
                var saved = File.Exists(ThemeSettingPath) ? File.ReadAllText(ThemeSettingPath).Trim() : null;
                return ThemeNames.Contains(saved) ? saved! : "System";
            }
            catch (IOException)
            {
                return "System";
            }
        }

        private static void SaveTheme(string name)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ThemeSettingPath)!);
                File.WriteAllText(ThemeSettingPath, name);
            }
            catch (IOException)
            {
                // The choice just won't persist between sessions.
            }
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

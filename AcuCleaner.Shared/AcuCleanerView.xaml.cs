using AcuCleaner.Models;
using AcuCleaner.Services;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AcuCleaner.Shared
{
    /// <summary>
    /// The AcuCleaner UI shared by the standalone WPF application and the Visual Studio extension.
    /// Host-specific behaviour (dialogs, closing, version info) is supplied through <see cref="IAcuCleanerHost"/>.
    /// </summary>
    public partial class AcuCleanerView : UserControl
    {
        private static AcuCleanerView? _instance;

        private readonly ObservableCollection<IISApp> _apps = new ObservableCollection<IISApp>();
        private List<IISApp> _allApps = new List<IISApp>();
        private readonly IProgress<string> _progressHandler;

        public AcuManager AcuManager { get; private set; }

        /// <summary>The Options menu. It is collapsed until a host adds items and makes it visible.</summary>
        public MenuItem OptionsMenu => optionsMenuItem;

        /// <summary>The host that provides dialogs and window operations. Must be set by the hosting control.</summary>
        public IAcuCleanerHost? Host { get; set; }

        public AcuCleanerView()
        {
            InitializeComponent();

            _instance = this;
            dataGrid.ItemsSource = _apps;

            _progressHandler = new Progress<string>(message =>
                Dispatcher.Invoke(() => statusLabel.Text = message));

            AcuManager = new AcuManager(_progressHandler);
        }

        public static void HandleError(string message)
        {
            if (_instance == null) return;

            _instance.Dispatcher.Invoke(() =>
                _instance.statusLabel.Text = $"Error: {message}");
            _instance.AcuManager.IISManager.Start();
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            progressBar.Visibility = Visibility.Collapsed;
            _progressHandler.Report("Ready");
            datePicker.SelectedDate = DateTime.Today;
            RefreshAppList();
        }

        private void RefreshAppList()
        {
            // Skip if controls haven't been fully initialized yet
            if (!IsLoaded)
                return;

            SetParameters();

            _allApps = AcuManager
                .GetAllInstances()
                .Filter()
                .OrderBy(x => x.InstanceName)
                .AddRowNumbers()
                .ToList();

            _apps.Clear();
            foreach (var app in _allApps)
                _apps.Add(app);

            instanceCountLabel.Text = $"{_apps.Count} found";
            _progressHandler.Report($"{_apps.Count} instance(s) loaded.");
        }

        private void FilterSelectedApps()
        {
            SetParameters();

            foreach (var selectedItem in dataGrid.SelectedItems.OfType<IISApp>())
                (AcuManager.CleanupParameters.Apps as List<IISApp>)?.Add(selectedItem);
        }

        private void SetFilterParameters()
        {
            AcuManager.FilterParameters = new FilterParameters
            {
                ShowActiveApps = checkBoxActive.IsChecked == true,
                ShowJunk = checkBoxJunk.IsChecked == true,
                ShowFiles = checkBoxIISFiles.IsChecked == true,
                ShowAspTempFiles = checkBoxAspTmpFiles.IsChecked == true,
                ShowDatabases = checkBoxDatabases.IsChecked == true,
                ShowRegistry = checkBoxRegistry.IsChecked == true,
                ShowSnapshots = checkBoxSnapshots.IsChecked == true,
                ShowCustomizations = checkBoxCustomizations.IsChecked == true,
                ShowBackups = checkBoxBackups.IsChecked == true,
                CutoffDate = datePicker.SelectedDate?.Date ?? DateTime.MinValue,
            };
        }

        private void SetCleanupParameters()
        {
            AcuManager.CleanupParameters = new CleanupParameters
            {
                CleanupIISApps = checkBoxCleanupIISApps.IsChecked == true,
                CleanupFiles = checkBoxCleanupFiles.IsChecked == true,
                CleanupDatabases = checkBoxCleanupDatabases.IsChecked == true,
                CleanupAspTemp = checkBoxCleanupAspTemp.IsChecked == true,
                CleanupSnapshots = checkBoxCleanupSnapshots.IsChecked == true,
                CleanupRegistry = checkBoxCleanupRegistry.IsChecked == true,
                CleanupCustomizations = checkBoxCleanupCustomizations.IsChecked == true,
                CleanupBackups = checkBoxCleanupBackups.IsChecked == true,
            };
        }

        private void SetParameters()
        {
            SetFilterParameters();
            SetCleanupParameters();
        }

        private bool Confirm(string message, string title)
            => Host?.Confirm(message, title) == true;

        private async Task DeleteSelectedAppsAsync()
        {
            FilterSelectedApps();

            if (!AcuManager.CleanupParameters.Apps.Any())
            {
                statusLabel.Text = "No rows selected.";
                return;
            }

            int count = AcuManager.CleanupParameters.Apps.Count();
            if (!Confirm($"Delete {count} selected app(s)?", "Confirm delete"))
            {
                statusLabel.Text = "Delete canceled.";
                return;
            }

            cardCleanup.IsEnabled = false;
            cardFilter.IsEnabled = false;
            progressBar.Visibility = Visibility.Visible;
            _progressHandler.Report($"Deleting {count} app(s)...");

            try
            {
                await Task.Run(() => AcuManager.Cleanup());
                _progressHandler.Report($"Deleted {count} app(s).");
                RefreshAppList();
            }
            catch (Exception ex)
            {
                _progressHandler.Report($"Delete failed: {ex.Message}");
            }
            finally
            {
                progressBar.Visibility = Visibility.Collapsed;
                cardCleanup.IsEnabled = true;
                cardFilter.IsEnabled = true;
            }
        }

        /// <summary>Handles the AcuCleaner keyboard shortcuts; hosts can forward key events that bypass the view.</summary>
        public void HandleKeyDown(object sender, KeyEventArgs e)
        {
            bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;

            if (e.Key == Key.F5)
                RefreshAppList();
            else if (e.Key == Key.F1)
                ShowAbout();
            else if (ctrl && e.Key == Key.R)
                ResetPassword();
            else if (ctrl && e.Key == Key.L)
                EnableLegacyUI();
            else if (ctrl && e.Key == Key.M)
                EnableModernUISwitch();
            else if (ctrl && e.Key == Key.T)
                ExtendSessionTimeout();
            else if (ctrl && e.Key == Key.P)
                ApplyAllPatches();
            else
                return;

            e.Handled = true;
        }

        private void Filter_Changed(object sender, RoutedEventArgs e) => RefreshAppList();

        private void DatePicker_SelectedDateChanged(object? sender,
            SelectionChangedEventArgs e) => RefreshAppList();

        private async void ButtonClean_Click(object sender, RoutedEventArgs e)
        {
            await DeleteSelectedAppsAsync();
        }

        private async void ButtonCleanAll_Click(object sender, RoutedEventArgs e)
        {
            dataGrid.SelectAll();
            await DeleteSelectedAppsAsync();
        }

        private void RefreshMenuItem_Click(object sender, RoutedEventArgs e)
        {
            RefreshAppList();
        }

        private void ExitMenuItem_Click(object sender, RoutedEventArgs e)
        {
            Host?.Close();
        }

        private void ResetPassword(bool showWarning = true)
        {
            FilterSelectedApps();

            if (showWarning)
            {
                int count = AcuManager.CleanupParameters.Apps.Count();
                if (Confirm(
                    $"This action will reset password for {count} selected instance(s). Are you sure you want to continue?",
                    "Confirm Action"))
                {
                    AcuManager.DatabaseManager.ResetPassword(AcuManager.CleanupParameters);
                }
            }
            else
            {
                AcuManager.DatabaseManager.ResetPassword(AcuManager.CleanupParameters);
            }
        }

        private void EnableLegacyUI(bool showWarning = true)
        {
            FilterSelectedApps();

            if (showWarning)
            {
                int count = AcuManager.CleanupParameters.Apps.Count();
                if (Confirm(
                    $"This action will enable Legacy UI for {count} selected instance(s). Are you sure you want to continue?",
                    "Confirm Action"))
                {
                    AcuManager.WebConfigManager.EnableLegacyUI(AcuManager.CleanupParameters);
                }
            }
            else
            {
                AcuManager.WebConfigManager.EnableLegacyUI(AcuManager.CleanupParameters);
            }
        }

        private void EnableModernUISwitch(bool showWarning = true)
        {
            FilterSelectedApps();

            if (showWarning)
            {
                int count = AcuManager.CleanupParameters.Apps.Count();
                if (Confirm(
                    $"This action will enable Modern UI switch for {count} selected instance(s). Are you sure you want to continue?",
                    "Confirm Action"))
                {
                    AcuManager.WebConfigManager.EnableModernUISwitch(AcuManager.CleanupParameters);
                }
            }
            else
            {
                AcuManager.WebConfigManager.EnableModernUISwitch(AcuManager.CleanupParameters);
            }
        }

        private void ExtendSessionTimeout(bool showWarning = true)
        {
            FilterSelectedApps();

            if (showWarning)
            {
                int count = AcuManager.CleanupParameters.Apps.Count();
                if (Confirm(
                    $"This action will set session timeout to 1 day for {count} selected instance(s). Are you sure you want to continue?",
                    "Confirm Action"))
                {
                    AcuManager.WebConfigManager.ExtendSessionTimeout(AcuManager.CleanupParameters);
                }
            }
            else
            {
                AcuManager.WebConfigManager.ExtendSessionTimeout(AcuManager.CleanupParameters);
            }
        }

        private void ApplyAllPatches()
        {
            FilterSelectedApps();

            int count = AcuManager.CleanupParameters.Apps.Count();
            if (Confirm(
                $"This action will apply all patches to {count} selected instance(s). Are you sure you want to continue?",
                "Confirm Action"))
            {
                ResetPassword(showWarning: false);
                EnableLegacyUI(showWarning: false);
                EnableModernUISwitch(showWarning: false);
                ExtendSessionTimeout(showWarning: false);
            }
        }

        private void ResetPasswordMenuItem_Click(object sender, RoutedEventArgs e)
        {
            ResetPassword();
        }

        private void EnableLegacyUIMenuItem_Click(object sender, RoutedEventArgs e)
        {
            EnableLegacyUI();
        }

        private void EnableModernUISwitchMenuItem_Click(object sender, RoutedEventArgs e)
        {
            EnableModernUISwitch();
        }

        private void ExtendSessionTimeoutMenuItem_Click(object sender, RoutedEventArgs e)
        {
            ExtendSessionTimeout();
        }

        private void ApplyAllPatchesMenuItem_Click(object sender, RoutedEventArgs e)
        {
            ApplyAllPatches();
        }

        private void DataGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            var originalSource = e.OriginalSource as DependencyObject;
            if (originalSource == null)
                return;

            var cell = FindVisualParent<DataGridCell>(originalSource);
            if (cell == null || !(cell.DataContext is IISApp app))
                return;

            var propertyName = !string.IsNullOrEmpty(cell.Column?.SortMemberPath)
                ? cell?.Column?.SortMemberPath
                : (cell.Column as DataGridBoundColumn)?.Binding is System.Windows.Data.Binding binding
                    ? binding.Path.Path
                    : null;

            OpenProperty(app, propertyName);
        }

        // Details values are not grid cells, so they carry the property name in Tag and are opened on double-click.
        private void DetailValue_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 2 || sender is not FrameworkElement { DataContext: IISApp app } element)
                return;

            OpenProperty(app, element.Tag as string);
            e.Handled = true;
        }

        private void OpenProperty(IISApp app, string? propertyName)
        {
            switch (propertyName)
            {
                case nameof(IISApp.InstanceName):
                    AcuManager.IISManager.OpenInBrowser(app.InstanceUrl);
                    break;
                case nameof(IISApp.Path):
                    AcuManager.FileSystemManager.OpenInExplorer(app.Path);
                    break;
                case nameof(IISApp.AspTempFilesPath):
                    AcuManager.FileSystemManager.OpenInExplorer(app.AspTempFilesPath);
                    break;
                case nameof(IISApp.CustomizationPath):
                    AcuManager.FileSystemManager.OpenInExplorer(app.CustomizationPath);
                    break;
                case nameof(IISApp.BackupPath):
                    AcuManager.FileSystemManager.OpenInExplorer(app.BackupPath);
                    break;
                case nameof(IISApp.SnapshotPath):
                    AcuManager.FileSystemManager.OpenInExplorer(app.SnapshotPath);
                    break;
                case nameof(IISApp.RegistryPath):
                    AcuManager.RegistryManager.OpenInRegedit(app.RegistryPath);
                    break;
            }
        }

        private static T? FindVisualParent<T>(DependencyObject child) where T : DependencyObject
        {
            while (child != null)
            {
                if (child is T typed)
                    return typed;

                child = VisualTreeHelper.GetParent(child);
            }

            return null;
        }

        private void AboutMenuItem_Click(object sender, RoutedEventArgs e)
        {
            ShowAbout();
        }

        private void ShowAbout()
        {
            var assembly = Host?.HostAssembly ?? System.Reflection.Assembly.GetExecutingAssembly();
            var version = System.Diagnostics.FileVersionInfo.GetVersionInfo(assembly.Location).FileVersion;

            Host?.ShowMessage($"AcuCleaner\nFile version: {version}", "About");
        }
    }
}
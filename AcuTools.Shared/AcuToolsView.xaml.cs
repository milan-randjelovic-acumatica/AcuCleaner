using AcuTools.Models;
using AcuTools.Services;
using AcuTools.Services.Azure;
using AcuTools.Services.Common;
using AcuTools.Services.Updates;
using Microsoft.TeamFoundation.Build.WebApi;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml;
using System.Xml.Linq;

namespace AcuTools.Shared
{
    /// <summary>
    /// The AcuTools UI shared by the standalone WPF application and the Visual Studio extension.
    /// Host-specific behaviour (dialogs, closing, version info) is supplied through <see cref="IAcuToolsHost"/>.
    /// </summary>
    public partial class AcuToolsView : UserControl
    {
        private static AcuToolsView? _instance;
        private readonly UpdateService _updateService = new UpdateService();
        private bool _startupUpdateCheckDone;
        private readonly ObservableCollection<IISApp> _apps = new ObservableCollection<IISApp>();
        private readonly ObservableCollection<Build> _packages = new ObservableCollection<Build>();
        private List<IISApp> _allApps = new List<IISApp>();
        private List<Build> _allPackages = new List<Build>();
        private readonly SemaphoreSlim _appRefreshLock = new SemaphoreSlim(1, 1);
        private int _pendingAppRefreshes;
        private readonly DropdownLoadState _branchState = new DropdownLoadState();
        private readonly DropdownLoadState _definitionState = new DropdownLoadState();
        private readonly DropdownLoadState _projectState = new DropdownLoadState();
        private string _selectedProjectName = string.Empty;
        private int _selectedDefinitionId;
        private string _packagesBranch = string.Empty;
        private readonly IProgress<string> _progressHandler;
        private bool _isLoadingUserSettings;

        private string UserSettingsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), typeof(AcuManager).Name, $"UserSettings.xml");

        public AcuManager AcuManager { get; private set; }

        public static readonly DependencyProperty CanDownloadProperty = DependencyProperty.Register(nameof(CanDownload), typeof(bool), typeof(AcuToolsView), new PropertyMetadata(true));

        /// <summary>False while a package download is running; the Download buttons are bound to it.</summary>
        public bool CanDownload
        {
            get => (bool)GetValue(CanDownloadProperty);
            private set => SetValue(CanDownloadProperty, value);
        }

        public static readonly DependencyProperty CanCleanProperty = DependencyProperty.Register(nameof(CanClean), typeof(bool), typeof(AcuToolsView), new PropertyMetadata(true));

        /// <summary>False while a cleanup is running; the row Remove buttons are bound to it.</summary>
        public bool CanClean
        {
            get => (bool)GetValue(CanCleanProperty);
            private set => SetValue(CanCleanProperty, value);
        }

        public static readonly DependencyProperty DownloadingBuildIdProperty = DependencyProperty.Register(nameof(DownloadingBuildId), typeof(int?), typeof(AcuToolsView), new PropertyMetadata(null));

        /// <summary>Id of the build whose package is being downloaded, or null when no download is running.</summary>
        public int? DownloadingBuildId
        {
            get => (int?)GetValue(DownloadingBuildIdProperty);
            private set => SetValue(DownloadingBuildIdProperty, value);
        }

        private CancellationTokenSource? _downloadCts;

        public static readonly DependencyProperty OutputFolderProperty = DependencyProperty.Register(nameof(OutputFolder), typeof(string), typeof(AcuToolsView), new PropertyMetadata(string.Empty));

        /// <summary>The output folder text; the package rows are bound to it to find out which packages are already downloaded.</summary>
        public string OutputFolder
        {
            get => (string)GetValue(OutputFolderProperty);
            private set => SetValue(OutputFolderProperty, value);
        }

        public static readonly DependencyProperty PackageStateVersionProperty = DependencyProperty.Register(nameof(PackageStateVersion), typeof(int), typeof(AcuToolsView), new PropertyMetadata(0));

        /// <summary>Changed whenever package files may have been added or removed, so the package rows re-check the output folder.</summary>
        public int PackageStateVersion
        {
            get => (int)GetValue(PackageStateVersionProperty);
            private set => SetValue(PackageStateVersionProperty, value);
        }

        /// <summary>The Options menu. It is collapsed until a host adds items and makes it visible.</summary>
        public MenuItem OptionsMenu => optionsMenuItem;

        /// <summary>The host that provides dialogs and window operations. Must be set by the hosting control.</summary>
        private IAcuToolsHost? _host;
        public IAcuToolsHost? Host
        {
            get => _host;
            set
            {
                _host = value;
                AcuManager.AzureDevOpsManager.ConfirmCliInstall = value == null
                    ? null
                    : () => value.Confirm("Azure CLI is required to access Azure DevOps. AcuTools will download the official Microsoft installer and request Windows permission to install it. Continue?", "Install Azure CLI");
            }
        }

        public AcuToolsView()
        {
            InitializeComponent();

            _instance = this;
            dataGrid.ItemsSource = _apps;
            azureDevOpsItemsGrid.ItemsSource = _packages;

            _progressHandler = new Progress<string>(message =>
                Dispatcher.Invoke(() => statusLabel.Text = message));

            AcuManager = new AcuManager(_progressHandler);

            textBoxOutputFilePath.TextChanged += (s, e) => OutputFolder = textBoxOutputFilePath.Text;
        }

        public static void HandleError(string message)
        {
            if (_instance == null) return;

            _instance.Dispatcher.Invoke(() =>
                _instance.statusLabel.Text = $"Error: {message}");
            _instance.AcuManager.IISManager.Start();
        }

        private async void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            string? error = null;
            _isLoadingUserSettings = true;
            try
            {
                textBoxOutputFilePath.Text = GetDefaultDownloadFolder();
                datePicker.SelectedDate = DateTime.Today;
                error = LoadUserSettings();
            }
            finally
            {
                _isLoadingUserSettings = false;
            }

            await RefreshAppList();
            if (error != null)
                statusLabel.Text = error;

            // Checked after the app list loads so a pending update prompt/download never delays startup.
            if (!_startupUpdateCheckDone)
            {
                _startupUpdateCheckDone = true;
                await CheckForUpdatesAsync(silent: true);
            }
        }

        private static string GetDefaultDownloadFolder()
            => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

        private IEnumerable<CheckBox> GetFilterCheckBoxes()
            => new[]
            {
                checkBoxActive,
                checkBoxJunk,
                checkBoxIISFiles,
                checkBoxAspTmpFiles,
                checkBoxSnapshots,
                checkBoxCustomizations,
                checkBoxBackups,
                checkBoxDatabases,
                checkBoxRegistry,
            };

        private string? LoadUserSettings()
        {
            if (!File.Exists(UserSettingsPath))
                return null;

            try
            {
                var root = XDocument.Load(UserSettingsPath).Root;
                if (root == null)
                    return "Unable to load saved settings: the settings file is empty.";

                foreach (var checkBox in GetFilterCheckBoxes())
                {
                    if (bool.TryParse(root.Element(checkBox.Name)?.Value, out var isChecked))
                        checkBox.IsChecked = isChecked;
                }

                LoadAzureDevOpsSettings(root.Element("AzureDevOps"));
                return null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is XmlException)
            {
                return $"Unable to load saved settings: {ex.Message}";
            }
        }

        private void LoadAzureDevOpsSettings(XElement? settings)
        {
            if (settings == null)
                return;

            if (settings.Element("OrganizationUrl") is XElement organizationUrl)
                textBoxOrganizationUrl.Text = organizationUrl.Value;
            if (settings.Element("ProjectName") is XElement projectName && !string.IsNullOrWhiteSpace(projectName.Value))
            {
                _selectedProjectName = projectName.Value;
                SelectProject(_selectedProjectName);
            }
            if (settings.Element("BranchName") is XElement branchName)
            {
                comboBoxBranchName.Text = branchName.Value;
                _packagesBranch = AddBranchPrefix(branchName.Value);
            }
            if (settings.Element("ArtifactName") is XElement artifactName)
                textBoxArtifactName.Text = artifactName.Value;
            if (settings.Element("OutputFilePath") is XElement outputFilePath)
                textBoxOutputFilePath.Text = outputFilePath.Value;

            if (int.TryParse(settings.Element("FlexPackagingDefinitionId")?.Value, out var definitionId) && definitionId > 0)
            {
                _selectedDefinitionId = definitionId;
                var definitionName = settings.Element("DefinitionName")?.Value ?? string.Empty;
                _definitionState.Updating = true;
                try
                {
                    comboBoxDefinition.ItemsSource = new[] { new AzureDevOpsDefinition(definitionId, definitionName) };
                    comboBoxDefinition.SelectedIndex = 0;
                }
                finally
                {
                    _definitionState.Updating = false;
                }
            }
        }

        private async Task RefreshAppList()
        {
            // Skip if controls haven't been fully initialized yet
            if (!IsLoaded)
                return;

            instancesProgressBar.Visibility = Visibility.Visible;
            _pendingAppRefreshes++;

            // AcuManager keeps its working state between calls, so refreshes run one at a time.
            await _appRefreshLock.WaitAsync();
            try
            {
                // Only the filter is needed; replacing CleanupParameters here would wipe the apps picked for a pending cleanup.
                SetFilterParameters();

                _allApps = await Task.Run(() => AcuManager
                    .GetAllInstances()
                    .Filter()
                    .OrderBy(x => x.InstanceName)
                    .AddRowNumbers()
                    .ToList());

                instancesPager.SetTotalCount(_allApps.Count);
                ShowAppsPage();

                instanceCountLabel.Text = $"{_allApps.Count} found";
                _progressHandler.Report($"{_allApps.Count} instance(s) loaded.");
            }
            catch (Exception ex)
            {
                _progressHandler.Report($"Error: {ex.Message}");
            }
            finally
            {
                _appRefreshLock.Release();
                if (--_pendingAppRefreshes == 0)
                    instancesProgressBar.Visibility = Visibility.Collapsed;
            }
        }

        private void ShowAppsPage()
        {
            _apps.Clear();
            foreach (var app in _allApps.Skip(instancesPager.Skip).Take(instancesPager.PageSize))
                _apps.Add(app);

            // An Auto column collapses when the rows are cleared, so the width is taken from the measured button instead.
            Dispatcher.BeginInvoke(new Action(FitRemoveInstanceColumn), System.Windows.Threading.DispatcherPriority.Background);
        }

        private void FitRemoveInstanceColumn()
        {
            if (dataGrid.ItemContainerGenerator.ContainerFromIndex(0) is not DataGridRow row)
                return;

            var button = FindVisualChild<Button>(row, b => b.Tag as string == "RemoveInstanceButton");
            if (button == null)
                return;

            button.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            removeInstanceColumn.Width = Math.Ceiling(button.DesiredSize.Width);
        }

        private static T? FindVisualChild<T>(DependencyObject parent, Func<T, bool> predicate) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T match && predicate(match))
                    return match;

                var nested = FindVisualChild(child, predicate);
                if (nested != null)
                    return nested;
            }

            return null;
        }

        private void ShowPackagesPage()
        {
            _packages.Clear();
            foreach (var build in _allPackages.Skip(packagesPager.Skip).Take(packagesPager.PageSize))
                _packages.Add(build);
        }

        private string TrimBranchPrefix(string branch) => branch.StartsWith(Constants.BranchPrefix, StringComparison.OrdinalIgnoreCase) ? branch.Substring(Constants.BranchPrefix.Length) : branch;

        private string AddBranchPrefix(string branch)
        {
            branch = branch.Trim();
            return branch.Length == 0 || branch.StartsWith("refs/", StringComparison.OrdinalIgnoreCase) ? branch : Constants.BranchPrefix + branch;
        }

        private void ComboBoxBranchName_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_branchState.Updating || e.AddedItems.Count == 0)
                return;

            // The combo box text is updated after SelectionChanged, so defer reading it.
            Dispatcher.InvokeAsync(RefreshPackagesOnBranchChangeAsync, System.Windows.Threading.DispatcherPriority.Background);
        }

        private async void ComboBoxBranchName_CommitEdit(object sender, RoutedEventArgs e)
            => await RefreshPackagesOnBranchChangeAsync();

        private async Task RefreshPackagesOnBranchChangeAsync()
        {
            if (!IsLoaded || _branchState.Updating)
                return;

            SaveUserSettings();
            if (AddBranchPrefix(comboBoxBranchName.Text) != _packagesBranch)
                await RefreshPackagesList();
        }

        private async void ComboBoxProject_DropDownOpened(object sender, EventArgs e)
        {
            if (!_projectState.Loaded)
                await RefreshProjectsAsync();
        }

        private void ComboBoxProject_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Filtering removes the selected item from the view, which raises a selection change without an added item.
            if (_projectState.Updating || e.AddedItems.Count == 0 || !IsLoaded)
                return;

            var project = (string)e.AddedItems[0]!;
            ClearProjectFilter();
            if (project == _selectedProjectName)
                return;

            _selectedProjectName = project;
            SaveUserSettings();
            ResetForProjectChange();
        }

        // Definitions, branches and packages all belong to a project, so none of them are valid after it changes.
        private void ResetForProjectChange()
        {
            _selectedDefinitionId = 0;
            _definitionState.Loaded = false;
            _definitionState.Updating = true;
            try
            {
                comboBoxDefinition.ItemsSource = null;
                comboBoxDefinition.Text = string.Empty;
            }
            finally
            {
                _definitionState.Updating = false;
            }

            _branchState.Loaded = false;
            _branchState.Updating = true;
            try
            {
                comboBoxBranchName.ItemsSource = null;
            }
            finally
            {
                _branchState.Updating = false;
            }

            _allPackages = new List<Build>();
            packagesPager.SetTotalCount(0);
            ShowPackagesPage();
            packagesCountLabel.Text = string.Empty;
            _progressHandler.Report("Select a definition to list its packages.");
        }

        private void ComboBoxProject_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_projectState.Updating || !IsLoaded || comboBoxProject.ItemsSource == null)
                return;

            var text = comboBoxProject.Text;
            if (comboBoxProject.SelectedItem is string selected && selected == text)
                return;

            _projectState.Updating = true;
            try
            {
                var filter = text.Trim();
                var view = System.Windows.Data.CollectionViewSource.GetDefaultView(comboBoxProject.ItemsSource);
                view.Filter = filter.Length == 0
                    ? null
                    : (Predicate<object>)(item => ((string)item).IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0);

                // Filtering can drop the selection, which also clears the text the user is typing.
                comboBoxProject.Text = text;
                if (comboBoxProject.Template.FindName("PART_EditableTextBox", comboBoxProject) is TextBox editor)
                    editor.CaretIndex = text.Length;
            }
            finally
            {
                _projectState.Updating = false;
            }

            comboBoxProject.IsDropDownOpen = true;
        }

        private void ComboBoxProject_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || comboBoxProject.SelectedItem != null || comboBoxProject.ItemsSource == null)
                return;

            var first = System.Windows.Data.CollectionViewSource.GetDefaultView(comboBoxProject.ItemsSource).Cast<object>().FirstOrDefault();
            if (first != null)
            {
                comboBoxProject.SelectedItem = first;
                comboBoxProject.IsDropDownOpen = false;
                e.Handled = true;
            }
        }

        private void ComboBoxProject_CommitEdit(object sender, EventArgs e)
        {
            if (comboBoxProject.IsDropDownOpen)
                return;

            // Anything typed that was not picked is discarded in favor of the current project.
            SelectProject(_selectedProjectName);
            SaveUserSettings();
        }

        private void ClearProjectFilter()
        {
            if (comboBoxProject.ItemsSource != null)
                System.Windows.Data.CollectionViewSource.GetDefaultView(comboBoxProject.ItemsSource).Filter = null;
        }

        private void SelectProject(string name)
        {
            if (comboBoxProject.ItemsSource == null)
                return;

            _projectState.Updating = true;
            try
            {
                ClearProjectFilter();
                comboBoxProject.SelectedItem = ((IEnumerable<string>)comboBoxProject.ItemsSource).FirstOrDefault(p => p == name);
                comboBoxProject.Text = name;
            }
            finally
            {
                _projectState.Updating = false;
            }
        }

        private async Task RefreshProjectsAsync()
        {
            if (!IsLoaded || _projectState.Loading)
                return;

            if (string.IsNullOrWhiteSpace(textBoxOrganizationUrl.Text))
            {
                statusLabel.Text = "Enter an organization URL to load projects.";
                return;
            }

            _projectState.Loading = true;
            projectsProgressBar.Visibility = Visibility.Visible;
            try
            {
                SetAzureDevOpsParameters();

                var projects = await AcuManager.AzureDevOpsManager.GetProjectsAsync(AcuManager.AzureDevOpsParameters);

                _projectState.Updating = true;
                try
                {
                    comboBoxProject.ItemsSource = projects;
                }
                finally
                {
                    _projectState.Updating = false;
                }
                SelectProject(_selectedProjectName);

                _projectState.Loaded = true;
                _progressHandler.Report($"{projects.Count} project(s) loaded.");
            }
            catch (Exception ex)
            {
                statusLabel.Text = $"Error: {ex.Message}";
            }
            finally
            {
                _projectState.Loading = false;
                projectsProgressBar.Visibility = Visibility.Collapsed;
            }
        }

        private async void ComboBoxDefinition_DropDownOpened(object sender, EventArgs e)
        {
            if (!_definitionState.Loaded)
                await RefreshDefinitionsAsync();
        }

        private async void ComboBoxDefinition_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Filtering removes the selected item from the view, which raises a selection change without an added item.
            if (_definitionState.Updating || e.AddedItems.Count == 0 || !IsLoaded)
                return;

            var definition = (AzureDevOpsDefinition)e.AddedItems[0]!;
            ClearDefinitionFilter();
            if (definition.Id == _selectedDefinitionId)
                return;

            _selectedDefinitionId = definition.Id;
            SaveUserSettings();

            // The branch list belongs to the definition's repository.
            _branchState.Loaded = false;
            await RefreshPackagesList();
        }

        private void ComboBoxDefinition_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_definitionState.Updating || !IsLoaded || comboBoxDefinition.ItemsSource == null)
                return;

            var text = comboBoxDefinition.Text;
            if (comboBoxDefinition.SelectedItem is AzureDevOpsDefinition selected && selected.Name == text)
                return;

            _definitionState.Updating = true;
            try
            {
                var filter = text.Trim();
                var view = System.Windows.Data.CollectionViewSource.GetDefaultView(comboBoxDefinition.ItemsSource);
                view.Filter = filter.Length == 0
                    ? null
                    : (Predicate<object>)(item => ((AzureDevOpsDefinition)item).Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0);

                // Filtering can drop the selection, which also clears the text the user is typing.
                comboBoxDefinition.Text = text;
                if (comboBoxDefinition.Template.FindName("PART_EditableTextBox", comboBoxDefinition) is TextBox editor)
                    editor.CaretIndex = text.Length;
            }
            finally
            {
                _definitionState.Updating = false;
            }

            comboBoxDefinition.IsDropDownOpen = true;
        }

        private void ComboBoxDefinition_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || comboBoxDefinition.SelectedItem != null || comboBoxDefinition.ItemsSource == null)
                return;

            var first = System.Windows.Data.CollectionViewSource.GetDefaultView(comboBoxDefinition.ItemsSource).Cast<object>().FirstOrDefault();
            if (first != null)
            {
                comboBoxDefinition.SelectedItem = first;
                comboBoxDefinition.IsDropDownOpen = false;
                e.Handled = true;
            }
        }

        private void ComboBoxDefinition_CommitEdit(object sender, EventArgs e)
        {
            if (comboBoxDefinition.IsDropDownOpen)
                return;

            // Anything typed that was not picked is discarded in favor of the current definition.
            SelectDefinition(_selectedDefinitionId);
        }

        private void ClearDefinitionFilter()
        {
            if (comboBoxDefinition.ItemsSource != null)
                System.Windows.Data.CollectionViewSource.GetDefaultView(comboBoxDefinition.ItemsSource).Filter = null;
        }

        private void SelectDefinition(int id)
        {
            if (comboBoxDefinition.ItemsSource == null)
            {
                // Discard typed text that cannot be matched to anything yet.
                _definitionState.Updating = true;
                comboBoxDefinition.Text = string.Empty;
                _definitionState.Updating = false;
                return;
            }

            _definitionState.Updating = true;
            try
            {
                ClearDefinitionFilter();
                var definition = ((IEnumerable<AzureDevOpsDefinition>)comboBoxDefinition.ItemsSource).FirstOrDefault(d => d.Id == id);
                comboBoxDefinition.SelectedItem = definition;
                comboBoxDefinition.Text = definition?.Name ?? string.Empty;
            }
            finally
            {
                _definitionState.Updating = false;
            }
        }

        private async Task RefreshDefinitionsAsync()
        {
            if (!IsLoaded || _definitionState.Loading)
                return;

            if (string.IsNullOrWhiteSpace(textBoxOrganizationUrl.Text) || string.IsNullOrWhiteSpace(_selectedProjectName))
            {
                statusLabel.Text = "Select an organization and project to load definitions.";
                return;
            }

            _definitionState.Loading = true;
            definitionsProgressBar.Visibility = Visibility.Visible;
            try
            {
                SetAzureDevOpsParameters();

                var definitions = await AcuManager.AzureDevOpsManager.GetDefinitionsAsync(AcuManager.AzureDevOpsParameters);

                // Replacing the items must not change the definition that is currently selected.
                _definitionState.Updating = true;
                try
                {
                    comboBoxDefinition.ItemsSource = definitions;
                }
                finally
                {
                    _definitionState.Updating = false;
                }
                SelectDefinition(_selectedDefinitionId);

                _definitionState.Loaded = true;
                _progressHandler.Report($"{definitions.Count} definition(s) loaded.");
            }
            catch (Exception ex)
            {
                statusLabel.Text = $"Error: {ex.Message}";
            }
            finally
            {
                _definitionState.Loading = false;
                definitionsProgressBar.Visibility = Visibility.Collapsed;
            }
        }

        private async void ComboBoxBranchName_DropDownOpened(object sender, EventArgs e)
        {
            if (!_branchState.Loaded)
                await RefreshBranchesAsync();
        }

        private async Task RefreshBranchesAsync()
        {
            if (!IsLoaded || _branchState.Loading)
                return;

            if (string.IsNullOrWhiteSpace(textBoxOrganizationUrl.Text) || string.IsNullOrWhiteSpace(_selectedProjectName) || _selectedDefinitionId == 0)
            {
                statusLabel.Text = "Select an organization, project, and definition to load branches.";
                return;
            }

            _branchState.Loading = true;
            branchesProgressBar.Visibility = Visibility.Visible;
            try
            {
                SetAzureDevOpsParameters();

                var branches = await AcuManager.AzureDevOpsManager.GetBranchesAsync(AcuManager.AzureDevOpsParameters);

                // Replacing the items must not wipe the branch the user already typed or picked.
                var current = comboBoxBranchName.Text;
                _branchState.Updating = true;
                try
                {
                    comboBoxBranchName.ItemsSource = branches.Select(TrimBranchPrefix).ToList();
                    comboBoxBranchName.Text = current;
                }
                finally
                {
                    _branchState.Updating = false;
                }

                _branchState.Loaded = true;
                _progressHandler.Report($"{branches.Count} branch(es) loaded.");
            }
            catch (Exception ex)
            {
                statusLabel.Text = $"Error: {ex.Message}";
            }
            finally
            {
                _branchState.Loading = false;
                branchesProgressBar.Visibility = Visibility.Collapsed;
            }
        }

        private async Task RefreshPackagesList()
        {
            if (!IsLoaded)
                return;

            if (string.IsNullOrWhiteSpace(textBoxOrganizationUrl.Text) || string.IsNullOrWhiteSpace(_selectedProjectName) || _selectedDefinitionId == 0)
            {
                statusLabel.Text = "Select an organization, project, and definition to list packages.";
                return;
            }

            SetParameters();
            _packagesBranch = AcuManager.AzureDevOpsParameters.BranchName;

            packagesProgressBar.Visibility = Visibility.Visible;
            try
            {
                var builds = await AcuManager.AzureDevOpsManager.GetBuildsAsync(AcuManager.AzureDevOpsParameters);

                _allPackages = builds.ToList();
                packagesPager.SetTotalCount(_allPackages.Count);
                ShowPackagesPage();
            }
            catch (Exception ex)
            {
                statusLabel.Text = $"Error: {ex.Message}";
                return;
            }
            finally
            {
                packagesProgressBar.Visibility = Visibility.Collapsed;
            }

            packagesCountLabel.Text = $"{_allPackages.Count} found";
            _progressHandler.Report($"{_allPackages.Count} packages(s) loaded.");
        }

        // "Clean all" must cover every page, while the grid only holds the current one.
        private void FilterSelectedApps(bool allPages = false, IISApp? singleApp = null)
        {
            SetParameters();

            var apps = singleApp != null ? new List<IISApp> { singleApp }
                : allPages ? _allApps
                : dataGrid.SelectedItems.OfType<IISApp>().ToList();
            foreach (var app in apps)
                (AcuManager.CleanupParameters.Apps as List<IISApp>)?.Add(app);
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

        private void SetAzureDevOpsParameters()
        {
            AcuManager.AzureDevOpsParameters = new AzureDevOpsParameters
            {
                OrganizationUrl = textBoxOrganizationUrl.Text,
                AzureDevOpsScope = Constants.AzureDevOpsScope,
                ProjectName = _selectedProjectName,
                BranchName = AddBranchPrefix(comboBoxBranchName.Text),
                ArtifactName = textBoxArtifactName.Text,
                OutputFilePath = textBoxOutputFilePath.Text,
                FlexPackagingDefinitionId = _selectedDefinitionId,
            };
        }

        private void SetParameters()
        {
            SetFilterParameters();
            SetCleanupParameters();
            SetAzureDevOpsParameters();
        }

        private bool Confirm(string message, string title)
            => Host?.Confirm(message, title) == true;

        private async Task DeleteSelectedAppsAsync(bool allPages = false, IISApp? singleApp = null)
        {
            if (_cleanCts != null)
                return;

            FilterSelectedApps(allPages, singleApp);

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

            // The running button turns into Cancel; everything else is locked until the cleanup ends.
            var runningButton = allPages ? buttonCleanAll : buttonClean;
            var otherButton = allPages ? buttonClean : buttonCleanAll;
            var runningText = allPages ? cleanAllText : cleanText;
            var originalText = runningText.Text;
            var indicator = allPages ? cleanAllIndicator : cleanIndicator;

            CanClean = false;
            otherButton.IsEnabled = false;
            expanderCleanupOptions.IsEnabled = false;
            cardFilter.IsEnabled = false;
            runningText.Text = "Cancel";
            runningButton.ToolTip = "Cancel the cleanup";
            indicator.Visibility = Visibility.Visible;
            _progressHandler.Report($"Deleting {count} app(s)...");

            var originalToolTip = allPages ? "Clean all listed instances" : "Clean the selected instances";

            using (var cts = new CancellationTokenSource())
            {
                _cleanCts = cts;
                try
                {
                    await Task.Run(() => AcuManager.Cleanup(cts.Token));
                    _progressHandler.Report($"Deleted {count} app(s).");
                    await RefreshAppList();
                }
                catch (OperationCanceledException)
                {
                    await RefreshAppList();
                    _progressHandler.Report("Cleanup canceled.");
                }
                catch (Exception ex)
                {
                    _progressHandler.Report($"Delete failed: {ex.Message}");
                }
                finally
                {
                    _cleanCts = null;
                    indicator.Visibility = Visibility.Collapsed;
                    runningText.Text = originalText;
                    runningButton.ToolTip = originalToolTip;
                    CanClean = true;
                    otherButton.IsEnabled = true;
                    expanderCleanupOptions.IsEnabled = true;
                    cardFilter.IsEnabled = true;
                }
            }
        }

        /// <summary>Handles the AcuTools keyboard shortcuts; hosts can forward key events that bypass the view.</summary>
        public async void HandleKeyDown(object sender, KeyEventArgs e)
        {
            bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;

            if (e.Key == Key.F5)
                await RefreshAppList();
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

        private void OrganizationUrl_Changed(object sender, TextChangedEventArgs e)
        {
            if (_isLoadingUserSettings || !IsLoaded)
                return;

            _projectState.Loaded = false;
            _projectState.Updating = true;
            try
            {
                comboBoxProject.ItemsSource = null;
                comboBoxProject.Text = string.Empty;
            }
            finally
            {
                _projectState.Updating = false;
            }

            _selectedProjectName = string.Empty;
            ResetForProjectChange();
            SaveUserSettings();
        }

        private void AzureParameter_Changed(object sender, TextChangedEventArgs e)
        {
            if (_isLoadingUserSettings || !IsLoaded)
                return;

            SetAzureDevOpsParameters();
            SaveUserSettings();
        }

        private void SaveUserSettings()
        {
            if (_isLoadingUserSettings || !IsLoaded)
                return;

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(UserSettingsPath)!);
                new XDocument(
                    new XElement("Filters",
                        GetFilterCheckBoxes().Select(checkBox =>
                            new XElement(checkBox.Name, checkBox.IsChecked == true)),
                        new XElement("AzureDevOps",
                            new XElement("OrganizationUrl", textBoxOrganizationUrl.Text),
                            new XElement("ProjectName", _selectedProjectName),
                            new XElement("FlexPackagingDefinitionId", _selectedDefinitionId),
                            new XElement("DefinitionName", comboBoxDefinition.Text),
                            new XElement("BranchName", comboBoxBranchName.Text),
                            new XElement("ArtifactName", textBoxArtifactName.Text),
                            new XElement("OutputFilePath", textBoxOutputFilePath.Text))))
                    .Save(UserSettingsPath);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                statusLabel.Text = $"Unable to save settings: {ex.Message}";
            }
        }

        private async void Filter_Changed(object sender, RoutedEventArgs e)
        {
            if (_isLoadingUserSettings || !IsLoaded)
                return;

            await RefreshAppList();
            SaveUserSettings();
        }

        private async void DatePicker_SelectedDateChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingUserSettings || !IsLoaded)
                return;

            await RefreshAppList();
            SaveUserSettings();
        }

        private CancellationTokenSource? _cleanCts;

        private async void ButtonClean_Click(object sender, RoutedEventArgs e)
        {
            if (_cleanCts != null)
                _cleanCts.Cancel();
            else
                await DeleteSelectedAppsAsync();
        }

        // Same as "Clean selected", but only for the row the button belongs to.
        private async void ButtonRemoveInstance_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { DataContext: IISApp app } && _cleanCts == null)
                await DeleteSelectedAppsAsync(singleApp: app);
        }

        private async void ButtonCleanAll_Click(object sender, RoutedEventArgs e)
        {
            if (_cleanCts != null)
                _cleanCts.Cancel();
            else
                await DeleteSelectedAppsAsync(allPages: true);
        }

        // The row number is the position in the grid, including the offset of the current page.
        private void DataGrid_LoadingRow(object? sender, DataGridRowEventArgs e)
            => e.Row.Tag = instancesPager.Skip + e.Row.GetIndex() + 1;

        private void AzureDevOpsItemsGrid_LoadingRow(object? sender, DataGridRowEventArgs e)
            => e.Row.Tag = packagesPager.Skip + e.Row.GetIndex() + 1;

        private void InstancesPager_PageChanged(object? sender, EventArgs e) => ShowAppsPage();

        private void PackagesPager_PageChanged(object? sender, EventArgs e) => ShowPackagesPage();

        // Runs the default action: Install when the package is in the output folder, Download otherwise.
        private async void ButtonDownload_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { DataContext: Build build })
                return;

            // The button of the downloading row acts as Cancel.
            if (!CanDownload)
            {
                if (DownloadingBuildId == build.Id)
                    _downloadCts?.Cancel();
                return;
            }

            SetAzureDevOpsParameters();
            bool isDownloaded = AcuManager.AzureDevOpsManager.GetDownloadedPackagePath(AcuManager.AzureDevOpsParameters, build) != null;
            await DownloadAsync(build, download: !isDownloaded, install: isDownloaded);
        }

        private void ButtonDownloadMenu_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { DataContext: Build build } button || !CanDownload)
                return;

            // Opens the same context menu as a right click on the row, so that all actions behave identically.
            var row = FindVisualParent<DataGridRow>(button);
            var grid = azureDevOpsItemsGrid;
            var menu = grid.ContextMenu;
            if (row == null || menu == null)
                return;

            grid.SelectedItems.Clear();
            row.IsSelected = true;
            row.Focus();

            UpdatePackageMenuItems(menu.Items.OfType<MenuItem>().Where(i => i.Tag is string), build);

            menu.PlacementTarget = grid;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.PlacementRectangle = new Rect(button.TranslatePoint(new Point(0, 0), grid), button.RenderSize);
            menu.IsOpen = true;
        }

        private void PackagesGrid_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            DataGrid_ContextMenuOpening(sender, e);
            if (e.Handled || sender is not DataGrid { ContextMenu: { } menu } grid)
                return;

            var packageItems = menu.Items.OfType<MenuItem>().Where(i => i.Tag is string).ToList();
            if (grid.SelectedItems.Count == 1 && grid.SelectedItem is Build build)
            {
                UpdatePackageMenuItems(packageItems, build);
            }
            else
            {
                // The package actions work on a single build.
                foreach (var item in packageItems)
                {
                    item.IsEnabled = false;
                    item.FontWeight = FontWeights.Normal;
                }
            }
        }

        /// <summary>
        /// Enables the package actions that apply to the build and makes the default one bold: Install when the package
        /// is already in the output folder, Download otherwise. With <paramref name="hideNotApplicable"/> the actions that
        /// do not fit the state of the package are hidden (Download actions when it is downloaded, Install and Remove when it is not);
        /// otherwise all actions stay visible.
        /// </summary>
        private void UpdatePackageMenuItems(IEnumerable<MenuItem> menuItems, Build build, bool hideNotApplicable = false)
        {
            SetAzureDevOpsParameters();
            bool isDownloaded = AcuManager.AzureDevOpsManager.GetDownloadedPackagePath(AcuManager.AzureDevOpsParameters, build) != null;
            bool canDownload = CanDownload
                && build.Status == BuildStatus.Completed
                && (build.Result == BuildResult.Succeeded || build.Result == BuildResult.PartiallySucceeded);

            foreach (var item in menuItems)
            {
                switch (item.Tag as string)
                {
                    case "Download":
                    case "DownloadInstall":
                        item.Visibility = hideNotApplicable && isDownloaded ? Visibility.Collapsed : Visibility.Visible;
                        item.IsEnabled = canDownload && !isDownloaded;
                        break;
                    case "Install":
                    case "Remove":
                        item.Visibility = hideNotApplicable && !isDownloaded ? Visibility.Collapsed : Visibility.Visible;
                        item.IsEnabled = isDownloaded && CanDownload;
                        break;
                    default:
                        continue;
                }

                var isDefault = item.Tag as string == (isDownloaded ? "Install" : "Download");
                item.FontWeight = isDefault ? FontWeights.Bold : FontWeights.Normal;
            }
        }

        private void RemoveMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (GetMenuItemBuild(sender) is not { } build)
                return;

            SetAzureDevOpsParameters();
            var manager = AcuManager.AzureDevOpsManager;
            var packagePath = manager.GetDownloadedPackagePath(AcuManager.AzureDevOpsParameters, build);
            if (packagePath == null)
            {
                PackageStateVersion++;
                return;
            }

            if (Confirm($"This will delete the package file and the folder it was extracted to (if any):\n\n{packagePath}\n\nAre you sure you want to continue?", "Remove package"))
            {
                manager.RemovePackage(packagePath);
                PackageStateVersion++;
            }
        }

        private async void DownloadMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (GetMenuItemBuild(sender) is { } build)
                await DownloadAsync(build, download: true, install: false);
        }

        private async void DownloadAndInstallMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (GetMenuItemBuild(sender) is { } build)
                await DownloadAsync(build, download: true, install: true);
        }

        private async void InstallMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (GetMenuItemBuild(sender) is { } build)
                await DownloadAsync(build, download: false, install: true);
        }

        private static Build? GetMenuItemBuild(object sender)
        {
            var target = ((sender as MenuItem)?.Parent as ContextMenu)?.PlacementTarget;
            return target switch
            {
                DataGrid { SelectedItems.Count: 1 } grid => grid.SelectedItem as Build,
                FrameworkElement element => element.DataContext as Build,
                _ => null,
            };
        }

        private async Task DownloadAsync(Build build, bool download, bool install)
        {
            // The button of the downloading row acts as Cancel.
            if (!CanDownload)
            {
                if (DownloadingBuildId == build.Id)
                    _downloadCts?.Cancel();
                return;
            }

            // Disables the other Download buttons until the current operation finishes.
            SetAzureDevOpsParameters();
            CanDownload = false;
            DownloadingBuildId = build.Id;

            using (var cts = new CancellationTokenSource())
            {
                _downloadCts = cts;
                try
                {
                    var manager = AcuManager.AzureDevOpsManager;

                    if (download)
                    {
                        _progressHandler.Report($"Downloading package {build.BuildNumber}...");
                        var result = await manager.DownloadPackageAsync(AcuManager.AzureDevOpsParameters, build, cts.Token);
                        if (result == PackageDownloadResult.Corrupted)
                        {
                            Host?.ShowMessage($"The downloaded package {build.BuildNumber} is corrupted (invalid zip archive). The file was removed. Please try downloading it again.", "Corrupted package");
                        }

                        if (result != PackageDownloadResult.Succeeded)
                            return;
                    }

                    if (install)
                    {
                        var packagePath = manager.GetDownloadedPackagePath(AcuManager.AzureDevOpsParameters, build);
                        if (packagePath == null)
                        {
                            Host?.ShowMessage($"The package {build.BuildNumber} was not found in the output folder. Download it first.", "Package not found");
                            return;
                        }

                        // A package that was already in the output folder may have been extracted before; a fresh download is always extracted again.
                        var installResult = await manager.InstallPackageAsync(packagePath, reuseExtracted: !download, cancellationToken: cts.Token);
                        if (installResult == PackageInstallResult.InstallerNotFound)
                        {
                            Host?.ShowMessage($"ac.exe was not found in the package {build.BuildNumber}. See the status bar for the extracted folder.", "Installer not found");
                        }
                    }
                }
                finally
                {
                    _downloadCts = null;
                    DownloadingBuildId = null;
                    CanDownload = true;
                    PackageStateVersion++;
                }
            }
        }

        private async void ButtonRefreshInstances_Click(object sender, RoutedEventArgs e)
        {
            await RefreshAppList();
        }

        private async void ButtonRefreshPackages_Click(object sender, RoutedEventArgs e)
        {
            await RefreshPackagesList();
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

        private void OpenInBrowserMenuItem_Click(object sender, RoutedEventArgs e)
        {
            foreach (var app in dataGrid.SelectedItems.OfType<IISApp>().ToList())
                AcuManager.IISManager.OpenInBrowser(app.InstanceUrl);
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

        // Right-click selects the row under the cursor (keeping an existing multi-selection if the row is already part of it).
        private void DataGrid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is not DependencyObject source)
                return;

            var row = FindVisualParent<DataGridRow>(source);
            if (row == null || row.IsSelected || sender is not DataGrid grid)
                return;

            grid.SelectedItems.Clear();
            row.IsSelected = true;
            row.Focus();
        }

        private void DataGrid_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (sender is not DataGrid grid || grid.SelectedItems.Count == 0 || e.OriginalSource is not DependencyObject source || FindVisualParent<DataGridRow>(source) == null)
                e.Handled = true;
        }

        private void OpenBuildInBrowserMenuItem_Click(object sender, RoutedEventArgs e)
        {
            foreach (var build in azureDevOpsItemsGrid.SelectedItems.OfType<Build>().ToList())
            {
                var url = GetBuildUrl(build);
                if (url == null)
                {
                    _progressHandler.Report($"Build {build.BuildNumber} has no URL.");
                    continue;
                }

                AcuManager.IISManager.OpenInBrowser(url);
            }
        }

        private string? GetBuildUrl(Build build)
        {
            if (build.Links?.Links != null && build.Links.Links.TryGetValue("web", out var web) && web is Microsoft.VisualStudio.Services.WebApi.ReferenceLink { Href: { Length: > 0 } href })
                return href;

            return string.IsNullOrEmpty(build.Url) ? null : build.Url;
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

        private void DetailOpen_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: IISApp app } element)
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

        private async void CheckForUpdatesMenuItem_Click(object sender, RoutedEventArgs e)
            => await CheckForUpdatesAsync(silent: false);

        /// <param name="silent">When true (startup check), only a newly available version is reported; everything else, including failures, is ignored.</param>
        private async Task CheckForUpdatesAsync(bool silent)
        {
            const string title = "Check for updates";

            try
            {
                var currentVersion = GetHostFileVersion();

                var result = await _updateService.CheckForUpdatesAsync(currentVersion);

                switch (result.Status)
                {
                    case UpdateCheckStatus.LatestVersionUnknown:
                        if (!silent)
                            Host?.ShowMessage("Could not determine the latest version.", title);
                        break;
                    case UpdateCheckStatus.VersionsNotComparable:
                        if (!silent)
                            Host?.ShowMessage($"Latest release: {result.LatestTag}\nCurrent version: {currentVersion}\n\n{UpdateService.ReleasesPageUrl}", title);
                        break;
                    case UpdateCheckStatus.UpToDate:
                        if (!silent)
                            Host?.ShowMessage($"You are using the latest version ({currentVersion}).", title);
                        break;
                    case UpdateCheckStatus.UpdateAvailable:
                        if (Host == null)
                            break;

                        var selfUpdatePath = Host.SelfUpdatePath;
                        var canSelfUpdate = !string.IsNullOrEmpty(selfUpdatePath);
                        var question = canSelfUpdate
                            ? "Do you want to download and install it now? AcuTools will restart."
                            : "Do you want to download and install it now? The extension installer will ask you to close Visual Studio.";

                        if (Host.Confirm($"A new version is available: {result.LatestTag}\nCurrent version: {currentVersion}\n\n{question}", title))
                        {
                            if (canSelfUpdate)
                                await InstallUpdateAsync(result.LatestTag!, selfUpdatePath!, title);
                            else
                                await InstallVsixUpdateAsync(result.LatestTag!, title);
                        }
                        break;
                }
            }
            catch (Exception ex)
            {
                if (!silent)
                    Host?.ShowMessage($"Could not check for updates.\n{ex.Message}", title);
            }
        }

        private async Task InstallUpdateAsync(string tag, string targetPath, string title)
        {
            try
            {
                await _updateService.DownloadAndInstallAsync(tag, targetPath, _progressHandler);
            }
            catch (Exception ex)
            {
                statusLabel.Text = $"Update failed: {ex.Message}";
                Host?.ShowMessage($"Could not install the update.\n{ex.Message}\n\nYou can download it manually from {UpdateService.LatestReleaseUrl}", title);
                return;
            }

            statusLabel.Text = "Update installed. Restarting...";
            try
            {
                _updateService.StartInstalled(targetPath);
            }
            catch (Exception ex)
            {
                Host?.ShowMessage($"The update was installed but AcuTools could not be restarted. Please start it manually.\n{ex.Message}", title);
                return;
            }

            Host?.Close();
        }

        private async Task InstallVsixUpdateAsync(string tag, string title)
        {
            try
            {
                var vsixPath = await _updateService.DownloadVsixAsync(tag, _progressHandler);
                statusLabel.Text = "Starting the extension installer...";
                _updateService.StartVsixInstaller(vsixPath);
            }
            catch (Exception ex)
            {
                statusLabel.Text = $"Update failed: {ex.Message}";
                Host?.ShowMessage($"Could not download or start the update.\n{ex.Message}\n\nYou can download it manually from {UpdateService.LatestReleaseUrl}", title);
            }
        }

        private void ShowAbout()
        {
            Host?.ShowMessage($"AcuTools\nFile version: {GetHostFileVersion()}", "About");
        }

        private string GetHostFileVersion()
        {
            var path = Host?.HostFilePath ?? System.Reflection.Assembly.GetExecutingAssembly().Location;
            return System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileVersion ?? string.Empty;
        }

        private async void TabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // SelectionChanged bubbles up from selectors inside the tabs (DataGrid, ComboBox, ...); only react to tab changes.
            if (!ReferenceEquals(e.OriginalSource, sender))
                return;

            if (sender is TabControl tabControl)
            {
                var selectedTab = tabControl.SelectedItem as TabItem;

                // Switching tabs only loads a grid that is still empty; the Refresh buttons reload it explicitly.
                if (selectedTab?.Header?.ToString() == "Cleaner")
                {
                    if (_allApps.Count == 0)
                        await RefreshAppList();
                }
                else if (selectedTab?.Header?.ToString() == "Azure DevOps")
                {
                    if (string.IsNullOrWhiteSpace(textBoxOrganizationUrl.Text))
                    {
                        statusLabel.Text = "Enter an organization URL to load projects.";
                        return;
                    }

                    if (!_projectState.Loaded)
                        await RefreshProjectsAsync();
                    if (!_projectState.Loaded)
                        return;

                    if (string.IsNullOrWhiteSpace(_selectedProjectName) || _selectedDefinitionId == 0)
                    {
                        statusLabel.Text = "Select a project and definition to load packages.";
                        return;
                    }

                    if (_allPackages.Count == 0)
                    {
                        try
                        {
                            SetParameters();
                            await AcuManager.AzureDevOpsManager.EnsureAzureCliAuthenticatedAsync(AcuManager.AzureDevOpsParameters);
                            await RefreshPackagesList();
                        }
                        catch (OperationCanceledException)
                        {
                            statusLabel.Text = "Azure CLI setup or sign-in was declined. Packages were not refreshed.";
                        }
                        catch (Exception ex)
                        {
                            statusLabel.Text = $"Error: {ex.Message}";
                        }
                    }
                }
            }
        }
    }
}
using AcuTools.Shared;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AcuToolsVSExtension
{
    /// <summary>
    /// The WPF content hosted inside the AcuTools tool window.
    /// Wraps the <see cref="AcuToolsView"/> shared with the standalone AcuTools WPF application.
    /// </summary>
    public partial class AcuToolsToolWindowControl : UserControl, IAcuToolsHost
    {
        public AcuToolsToolWindowControl()
        {
            InitializeComponent();
            view.Host = this;

            UpdateThemeBrushes();
            Loaded += (s, e) => VSColorTheme.ThemeChanged += OnThemeChanged;
            Unloaded += (s, e) => VSColorTheme.ThemeChanged -= OnThemeChanged;
        }

        private void OnThemeChanged(ThemeChangedEventArgs e) => UpdateThemeBrushes();

        // Resolving the colors here instead of through XAML keeps them working regardless of how the tool window is hosted.
        private void UpdateThemeBrushes()
        {
            SetBrush("VsBackgroundBrush", EnvironmentColors.ToolWindowBackgroundColorKey);
            Resources["VsForegroundBrush"] = new SolidColorBrush(IsDarkTheme() ? Colors.White : Colors.Black);
            SetBrush("VsBorderBrush", EnvironmentColors.ToolWindowBorderColorKey);
            SetBlendedBrush("VsHoverBrush", 0.16);
            SetBlendedBrush("VsPressedBrush", 0.26);
            SetBlendedBrush("VsHoverBorderBrush", 0.4);
            SetBrush("VsDisabledBrush", EnvironmentColors.SystemGrayTextColorKey);
            SetBrush("VsMenuBackgroundBrush", EnvironmentColors.CommandBarMenuBackgroundGradientBeginColorKey);
            SetBrush("VsMenuBorderBrush", EnvironmentColors.CommandBarMenuBorderColorKey);
            SetBlendedBrush("VsMenuHoverBrush", 0.16);
            SetBrush("VsInputBackgroundBrush", EnvironmentColors.ComboBoxBackgroundColorKey);
            SetBrush("VsInputBorderBrush", EnvironmentColors.ComboBoxBorderColorKey);

            var accent = VSColorTheme.GetThemedColor(EnvironmentColors.SystemHighlightColorKey);
            SetBrush("VsAccentBrush", EnvironmentColors.SystemHighlightColorKey);
            SetBrush("VsAccentTextBrush", EnvironmentColors.SystemHighlightTextColorKey);
            SetShiftedBrush("VsAccentHoverBrush", accent, 0.15);
            SetShiftedBrush("VsAccentPressedBrush", accent, -0.15);

            SetBrush("CardBackgroundFillColorDefaultBrush", EnvironmentColors.ToolWindowBackgroundColorKey);
            SetBrush("CardStrokeColorDefaultBrush", EnvironmentColors.ToolWindowBorderColorKey);
            SetBrush("TextFillColorSecondaryBrush", EnvironmentColors.SystemGrayTextColorKey);
            Resources["TextFillColorPrimaryBrush"] = Resources["VsForegroundBrush"];
            Resources["SystemFillColorCautionBrush"] = new SolidColorBrush(Colors.Orange);

            SetBrush(SystemColors.MenuBrushKey, EnvironmentColors.CommandBarMenuBackgroundGradientBeginColorKey);
            SetBrush(SystemColors.MenuTextBrushKey, EnvironmentColors.CommandBarTextActiveColorKey);
            SetBrush(SystemColors.HighlightBrushKey, EnvironmentColors.SystemHighlightColorKey);
            SetBrush(SystemColors.HighlightTextBrushKey, EnvironmentColors.SystemHighlightTextColorKey);
        }

        // A neutral gray: the window background moved toward the text color, so it is light gray on dark themes and darker gray on light themes.
        private void SetBlendedBrush(string resourceKey, double amount)
        {
            var background = VSColorTheme.GetThemedColor(EnvironmentColors.ToolWindowBackgroundColorKey);
            byte target = IsDarkTheme() ? (byte)255 : (byte)0;
            byte Mix(byte from) => (byte)(from + (target - from) * amount);
            Resources[resourceKey] = new SolidColorBrush(Color.FromRgb(Mix(background.R), Mix(background.G), Mix(background.B)));
        }

        // Moves a color toward white (positive amount) or black (negative amount).
        private void SetShiftedBrush(string resourceKey, System.Drawing.Color color, double amount)
        {
            byte target = amount >= 0 ? (byte)255 : (byte)0;
            double factor = System.Math.Abs(amount);
            byte Mix(byte from) => (byte)(from + (target - from) * factor);
            Resources[resourceKey] = new SolidColorBrush(Color.FromRgb(Mix(color.R), Mix(color.G), Mix(color.B)));
        }

        private static bool IsDarkTheme()
        {
            var c = VSColorTheme.GetThemedColor(EnvironmentColors.ToolWindowBackgroundColorKey);
            return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) < 128;
        }

        private void SetBrush(object resourceKey, ThemeResourceKey colorKey)
        {
            var color = VSColorTheme.GetThemedColor(colorKey);
            Resources[resourceKey] = new SolidColorBrush(Color.FromArgb(color.A, color.R, color.G, color.B));
        }

        public string HostFilePath => Assembly.GetExecutingAssembly().Location;

        public string? SelfUpdatePath => null;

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
            if (AcuToolsToolWindow.Package?.FindToolWindow(typeof(AcuToolsToolWindow), 0, false) is ToolWindowPane pane
                && pane.Frame is IVsWindowFrame frame)
            {
                frame.CloseFrame((uint)__FRAMECLOSE.FRAMECLOSE_NoSave);
            }
        }

        private static VSConstants.MessageBoxResult ShowMessageBox(string message, string title, OLEMSGBUTTON buttons, OLEMSGICON icon)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            if (AcuToolsToolWindow.Package == null)
                return VSConstants.MessageBoxResult.IDABORT;

            int result = VsShellUtilities.ShowMessageBox(
                AcuToolsToolWindow.Package,
                message,
                title,
                icon,
                buttons,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_SECOND);

            return (VSConstants.MessageBoxResult)result;
        }
    }
}

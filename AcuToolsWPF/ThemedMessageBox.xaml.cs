using System.Windows;
using System.Windows.Controls;

namespace AcuToolsWPF
{
    /// <summary>
    /// Message dialog that follows the application's Fluent light/dark theme, unlike <see cref="MessageBox"/>.
    /// </summary>
    public partial class ThemedMessageBox : Window
    {
        private const string InfoGlyph = "\uE946";
        private const string WarningGlyph = "\uE7BA";

        private ThemedMessageBox(string message, string title, bool confirm)
        {
            InitializeComponent();

            Title = title;
            messageText.Text = message;

            iconText.Text = confirm ? WarningGlyph : InfoGlyph;
            iconText.SetResourceReference(
                TextBlock.ForegroundProperty,
                confirm ? "SystemFillColorCautionBrush" : "SystemFillColorAttentionBrush");

            if (confirm)
            {
                primaryButton.Content = "Yes";
                secondaryButton.Content = "No";
                // Confirmations guard destructive actions, so "No" is the default choice.
                Loaded += (_, _) => secondaryButton.Focus();
            }
            else
            {
                primaryButton.Content = "OK";
                secondaryButton.Visibility = Visibility.Collapsed;
                primaryButton.IsDefault = true;
                primaryButton.IsCancel = true;
                secondaryButton.IsCancel = false;
            }
        }

        private void PrimaryButton_Click(object sender, RoutedEventArgs e) => DialogResult = true;

        private void SecondaryButton_Click(object sender, RoutedEventArgs e) => DialogResult = false;

        public static bool Confirm(Window? owner, string message, string title)
            => Show(owner, message, title, confirm: true);

        public static void Inform(Window? owner, string message, string title)
            => Show(owner, message, title, confirm: false);

        private static bool Show(Window? owner, string message, string title, bool confirm)
        {
            var dialog = new ThemedMessageBox(message, title, confirm);
            if (owner != null)
            {
                dialog.Owner = owner;
                dialog.ThemeMode = owner.ThemeMode;
            }
            else
            {
                dialog.ThemeMode = Application.Current.ThemeMode;
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            return dialog.ShowDialog() == true;
        }
    }
}

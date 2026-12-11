using System.Configuration;
using System.Data;
using System.Windows;

namespace AcuToolsWPF
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            DispatcherUnhandledException += (sender, args) =>
            {
                AcuTools.Shared.AcuToolsView.HandleError(args.Exception.Message);
                args.Handled = true;
            };

            AppDomain.CurrentDomain.UnhandledException += (sender, args) =>
                AcuTools.Shared.AcuToolsView.HandleError(args.ExceptionObject?.ToString() ?? "An unexpected error occurred.");

            base.OnStartup(e);

            // Remove the executable left behind by a previous self-update.
            if (Environment.ProcessPath is { } processPath)
                new AcuTools.Services.Updates.UpdateService().CleanupPreviousVersion(processPath);
        }
    }

}

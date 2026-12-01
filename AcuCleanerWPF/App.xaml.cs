using System.Configuration;
using System.Data;
using System.Windows;

namespace AcuCleanerWPF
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
                AcuCleaner.Shared.AcuCleanerView.HandleError(args.Exception.Message);
                args.Handled = true;
            };

            AppDomain.CurrentDomain.UnhandledException += (sender, args) =>
                AcuCleaner.Shared.AcuCleanerView.HandleError(args.ExceptionObject?.ToString() ?? "An unexpected error occurred.");

            base.OnStartup(e);
        }
    }

}

using Microsoft.VisualStudio.Shell;
using System;
using System.ComponentModel.Design;
using Task = System.Threading.Tasks.Task;

namespace AcuToolsVSExtension
{
    /// <summary>
    /// Command handler for the Tools &gt; AcuTools menu item.
    /// </summary>
    internal sealed class AcuToolsCommand
    {
        public static readonly Guid CommandSet = new Guid("a1b2c3d4-e5f6-7890-abcd-ef1234567890");
        public const int CommandId = 0x0100;
        private readonly AsyncPackage _package;

        private AcuToolsCommand(AsyncPackage package, IMenuCommandService commandService)
        {
            _package = package ?? throw new ArgumentNullException(nameof(package));

            var menuCommandId = new CommandID(CommandSet, CommandId);
            var menuItem = new MenuCommand(Execute, menuCommandId);
            commandService.AddCommand(menuItem);
        }

        public static async Task InitializeAsync(AsyncPackage package)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(package.DisposalToken);

            AcuToolsToolWindow.Package = package;

            var commandService = await package.GetServiceAsync(typeof(IMenuCommandService)) as IMenuCommandService;
            if (commandService != null)
                _ = new AcuToolsCommand(package, commandService);
        }

        private void Execute(object sender, EventArgs e)
        {
            _ = _package.ShowToolWindowAsync(
                toolWindowType: typeof(AcuToolsToolWindow),
                id: 0,
                create: true,
                cancellationToken: _package.DisposalToken);
        }
    }
}

# Acu Tools

Acu Tools is a toolbox for Acumatica developers and administrators working on a local machine. It is available as a standalone Windows app and as a Visual Studio extension, and combines three groups of features:

- **Cleaner** - finds and removes leftovers of uninstalled Acumatica instances. It brings related IIS applications, folders, SQL Server databases, and Acumatica registry entries together in one list.
- **Instance administration** - applies maintenance changes to selected local instances: reset the admin password, switch between the legacy and modern UI, and extend the session timeout.
- **Azure DevOps packages** - lists builds of a packaging pipeline and downloads their artifacts without opening the Azure DevOps portal.

<img src="Docs/Standalone.png" alt="Acu Tools standalone app screenshot" width="600"> 
<img src="Docs/VSExtension.png" alt="Acu Tools Visual Studio extension screenshot" width="600"> 

## What the Cleaner finds

Acu Tools combines information from local IIS, configured local folders associated with IIS instances, SQL Server LocalDB, and local registry. The list shows an instance's status and installation date, along with any detected paths and database information.

- **Active** entries are found in IIS.
- **Inactive** entries are remnants found outside IIS, such as on disk, in a database, or in the registry.
- Folder artifacts include instance files, ASP.NET temporary files, snapshots, customizations, and backups.

Discovery depends on the local machine and the resources accessible to the current Windows account. SQL Server discovery uses Windows integrated authentication and checks LocalDB and `localhost`.

## Get started

### Standalone Windows app

1. Open the [Releases page](https://github.com/milan-randjelovic-acumatica/AcuCleaner/releases).
2. Download **`AcuTools.exe`** from a release's assets. Do not use GitHub's automatically generated source-code archives.
3. Run `AcuTools.exe` on a Windows x64 machine and approve the Windows administrator prompt.

The published app is a single, self-contained executable and does not require a separate .NET installation. Native libraries are bundled and extracted automatically at runtime. It is unsigned, so Windows may show a security warning.

### Visual Studio extension

The solution also contains the Acu Tools Visual Studio extension. When its VSIX is available (it is attached to each release), install it in Visual Studio 2022 version 17.14 or later, then open **Extensions > Acu Tools**. The extension hosts the same instance list, cleanup options, administrative tools, and Azure DevOps tab inside a Visual Studio tool window. The release executable described above is the standalone app, not the VSIX.

## Using the Cleaner

1. Start the app and wait for the instance list to load. Use **File > Refresh** (or **F5** in the extension) to scan again.
2. Use **Older than** to set the latest installation date to include. The **Active/Inactive** and resource checkboxes control which matching entries appear. Changing filters refreshes the list.
3. Select one or more rows. Double-click an instance name to open its local site in a browser (or right-click and choose **Open in Browser**); double-click a path, database, or registry location to open it in the associated Windows tool when supported.
4. In **Cleanup**, choose which resource types to remove, then choose **Clean** to process selected rows. **Clean all** selects every row currently shown by the filters and processes those rows.
5. Confirm the warning dialog and watch the status bar for progress or errors.

Cleanup categories can be enabled independently:

- IIS application registrations
- Instance folders
- ASP.NET temporary files
- Snapshot files
- Customization files
- Backup files
- SQL Server databases
- Acumatica registry entries

All cleanup categories are enabled by default. The list filters decide which instances are visible; the cleanup checkboxes decide which resource types are acted on. An instance can therefore have only some of its resources removed.

## Administrative tools

Select one or more rows, then right-click the instance list and choose an operation from the context menu (or use its keyboard shortcut). Each operation asks for confirmation. Right-clicking a row that is not already selected selects it first; right-clicking a row within a multi-selection keeps the selection.

- **Open in Browser** opens the local site of each selected instance.
- **Reset Password** (Ctrl+R) sets the Acumatica default password for admin user in each selected instance database. It also changes the database's password-policy settings and disables scheduled automation and push notification hooks. Change the password promptly and use only on instances you administer.
- **Enable Legacy UI** (Ctrl+L) sets `EnableLegacyUI=true` in the selected instance's `Web.config`.
- **Enable Modern UI Switch** (Ctrl+M) sets `EnableSiteMapSwitchUI=true` in the selected instance's `Web.config`.
- **Extend Session Timeout** (Ctrl+T) sets the session timeout to 1,440 minutes (one day) where a session-state setting exists in `Web.config`.
- **Apply All Patches** (Ctrl+P) performs the four operations above (reset password, enable legacy UI, enable modern UI switch, extend session timeout) on the selected instances.

## Azure DevOps packages

The **Azure DevOps** tab lists builds of a packaging pipeline and downloads a build's artifact as a ZIP file, so you can get a package without opening the Azure DevOps portal.

1. Open the **Azure DevOps** tab. The first time, Acu Tools asks Azure for an access token through the Azure CLI:
   - If the Azure CLI is not installed, Acu Tools offers to download the official installer and runs it (approve the Windows prompt).
   - If you are not signed in, a browser sign-in is started. Sign in with the account that has access to the organization.
2. Pick a **Branch** from the drop-down (or type one). The list shows the builds of that branch, newest first, with build number, branch, status, and finish date. Use **Refresh** to reload the list, and the row's details toggle to see queue/start/finish times, who requested the build, the commit, and the source URL.
3. Choose **Download** on a build. The artifact is saved as `<Artifact name>.zip` in the output folder. A download can be canceled by choosing the button again, and a partially downloaded file is deleted. Only one download runs at a time. Choosing the button runs its default action: **Download** saves the package. The arrow next to the button opens a menu where **Download & Install** also extracts the package to a folder named after the ZIP next to it (an existing folder with that name is replaced) and starts the installer (`setup.exe`, or an `.msi`) found inside it; approve the Windows prompt if one appears. When the package is already in the output folder, the button shows **Install** (the default), which does the same without downloading (if the extracted folder already exists and contains an installer, it is reused instead of extracting again), and the menu offers **Remove package**, which deletes the ZIP and its extracted folder after confirmation. The arrow menu lists only the actions that fit: **Download** and **Download & Install** when the package is not in the output folder, **Install** and **Remove package** when it is. The context menu always lists all four actions and disables the ones that do not apply (**Install** and **Remove package** need the package in the output folder; downloading needs a successfully completed build). The same actions are available in the context menu of a build row (right click). Progress and errors appear in the status bar.

Open **Additional settings** to change where builds come from:

- **Organization URL** - the Azure DevOps organization, for example `https://dev.azure.com/<organization>`. It must be filled in before the tab can load projects.
- **Project name** - the project that contains the pipeline. Type to filter, or open the drop-down to list the organization's projects.
- **Definition** - the build pipeline to list builds from. Type to filter, or open the drop-down to list the project's pipelines.
- **Artifact name** - the build artifact to download (default `xRPFlex`).
- **Output folder** - where the ZIP is written (default: your `Downloads` folder). If you enter a path with a file name, that file name is used instead.

Changing the organization or project clears the dependent lists (projects, definitions, branches, packages), which are reloaded when needed. The settings you enter are saved and restored the next time you start the app.

## Important safety notes

- Cleanup is destructive and has no undo. Database cleanup drops the selected database; folder cleanup recursively deletes selected folders; registry cleanup removes selected Acumatica registry subkeys. Back up anything you may need before continuing.
- Review the selected rows, cutoff date, and cleanup categories before confirming. **Clean all** means all currently displayed rows, not every possible Acumatica instance on the machine.
- Acu Tools stops IIS while removing IIS application registrations and starts it again afterward. Plan for a brief interruption to local IIS-hosted sites.
- Run with administrator rights. The standalone app requests elevation, and the operations may need access to IIS, protected files, the registry, and SQL Server.
- The utility is intended for local Acumatica development/administration environments. Do not use it against production data or instances unless you have an approved backup and change plan.

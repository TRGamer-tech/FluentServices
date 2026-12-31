# Contributing to FluentServices

First off, thank you for considering contributing to FluentServices! It is people like you that make this tool actually useful.

Before you submit a pull request or open an issue asking why the project will not compile, please review the following guidelines.

## What you need

- **The .NET 10 SDK.** That is all it takes to build the app and run the tests from the command line. `global.json` keeps the build on it when a newer SDK is installed as well, since the libraries treat warnings as errors and every SDK brings new ones.
- **Windows 10 1809 or later** to run the app and the tests that need it. The larger part of the tests runs on any system the SDK runs on, a Mac included.
- **Visual Studio 2026** with the "WinUI application development" workload, if you want a debugger and a XAML editor. Open `FluentServices.sln`. Visual Studio 2022 cannot build for .NET 10.

## Where things are

| Folder | What lives there |
|--------|------------------|
| `src/FluentServices.Core` | Everything that does not need a window: reading and changing services, their history, the pinned services, settings, the command line and the view models. No WinUI, so it builds and is tested anywhere. |
| `src/FluentServices` | The app: window, pages, dialogs, controls, and what talks to Windows on behalf of the UI (notification area icon, notifications, file dialogs). |
| `src/FluentServices.SetupHelper` | A small program inside the installer. When a newer version replaces an older one, it ends the running app before the older version uninstalls itself. It is built for .NET Framework 4.7.2, which every supported Windows has. |
| `tests/FluentServices.Tests` | Tests of Core and of the installer's helper. Most are plain unit tests. Those that install real services or read the event log are skipped where that is not possible. |
| `tests/FluentServices.TestService` | A service that does nothing but run, and that crashes, ends with an error or refuses to start when it is told to. The tests install it under names of their own and remove it again. |
| `tests/FluentServices.UITests` | Tests that start the built app and drive it through UI Automation. |
| `packaging/` | The script that completes the installer. |
| `website/` | The website. It reads the guide, the shortcuts, the commands and the pictures from this repository when it is built, and finds the sections of the README by their headings. See its [README](website/README.md). |
| `Assets/` | Images for the README and the installer, and in `Assets/Source` the drawings the app's icon is made from. The app's own assets are in `src/FluentServices/Assets`. |

The app's icon exists in several files, and a new drawing has to reach all of them: `src/FluentServices/Assets/AppIcon.ico` for the app, its window and the notification area, `Assets/AppIcon.png` as a plain picture of it, `Assets/Logo.png` and `Assets/Logo-dark.png` for the README, and `Assets/MSI-Logo.bmp` and `Assets/MSI-Banner.bmp` for the installer. The notification area icon is drawn from the image that `AppIcon.ico` has of its size, so the file needs one for 16, 20, 24 and 32 pixels at least: the small icon at a display scaling of 100, 125, 150 and 200 %. For 16, 20 and 24 pixels there is a drawing each in `Assets/Source` (`AppIcon-16.svg` and so on) with fewer parts and every edge on a whole pixel, as anything else blurs at that size. The larger images, and the icon in the other files, are made from `Assets/Source/AppIcon.svg`. The writing is set in [Selawik](https://github.com/microsoft/Selawik), Microsoft's open font with the widths of Segoe UI. The installer takes `MSI-Logo.bmp` at 493 by 58 pixels and `MSI-Banner.bmp` at 493 by 312, both as 24-bit bitmaps.

## Building and testing

```powershell
# The tests of Core. On Windows, run them from an elevated terminal to include the ones
# that install services; the names of those begin with FsTests_.
dotnet test tests/FluentServices.Tests

# The app, the way a release builds it: compiled for the processor, so it starts faster than
# what "dotnet build" makes.
dotnet publish src/FluentServices -c Release -p:Platform=x64 -o publish

# The UI tests, against that build. They need an elevated terminal and take over mouse and
# keyboard while they run. The services they install have names that begin with FsTests_,
# with the one exception described below.
$env:FS_APP_EXE = "$PWD\publish\FluentServices.exe"
dotnet test tests/FluentServices.UITests
```

Every push to `main` and every pull request runs all of this on Windows for x64 and ARM64 (`.github/workflows/build.yml`). The UI tests leave screenshots of what they saw as an artifact of the run, which is the quickest way to find out why one of them failed.

GitHub hosts no Windows 10. The nearest thing is Windows Server 2022, which is built on it: the older taskbar and menus, no Mica, and Segoe MDL2 Assets where Windows 11 has Segoe Fluent Icons. To see the app there, start the workflow by hand ("Run workflow") with `x64-runner` set to `windows-2022`: the x64 UI tests then run on that machine, and their screenshots show what a user of Windows 10 gets.

The screenshots in the README are taken by the UI tests as well, but only on request: when `FS_README_SCREENSHOTS` is `1`, as it is for the x64 build of the workflow. They need a display at a scale of 100 % with room for a window of 1280 by 800 pixels. For these the tests install services that look like a user's own, such as "Photo Sync" and "NAS Connection", which is the exception to the rule about names, with a program each in `C:\Program Files`, and remove both again afterwards. On a machine that already has a service of one of these names they take no pictures. The pictures are in the folder `readme` of the artifact `ui-artifacts-win-x64`, under the names they have in `Assets/`: look them over, then copy them there.

Three more kinds of UI test are worth knowing before you change something:

- **Accessibility.** `PageAccessibilityTests` and `DialogAccessibilityTests` scan every page and dialog with [Axe.Windows](https://github.com/microsoft/axe-windows), the engine of Accessibility Insights for Windows, and `KeyboardTests` walk each page with the Tab key. A failing scan names the rule, the element and where it is, and leaves an `.a11ytest` file in the artifacts that Accessibility Insights opens. Fix what the app gets wrong (a control without a name, two neighbours with the same one). Only a finding inside one of WinUI's own controls goes on the list in `AcceptedViolations.cs`, for that rule in that control, with the reason.
- **Display scaling.** `DisplayScalingTests` change the scaling of the main display while the app runs and put it back afterwards. They move every window on the desktop, so they only run when `FS_UI_CHANGE_DISPLAY_SCALING` is `1`, as it is for the x64 build of the workflow.
- **Administrator rights.** The tests have them all the time, the app usually does not. `ElevationTests` run it the way a user does: as an administrator whose programs have to ask Windows for the rights. For that they make an account and remove it again, so they only run when `FS_UI_MAKE_ACCOUNT` is `1` and Windows is set to grant the rights without asking. The workflow sees to both. Do not do that on your own computer.

## How to contribute

1. **Fork the repository** to your own GitHub account.
2. **Clone the project** to your local machine.
3. **Create a new branch** for your feature or bug fix (`git checkout -b feature/my-brilliant-idea`).
4. **Write your code** and make sure it actually compiles.
5. **Test your changes.** If you add a feature that stops or disables services, please make sure your own Windows still starts first.
6. **Commit your changes** with messages that say what changes for the user and why. "Fixed stuff" is not a descriptive message.
7. **Push to your fork** and submit a Pull Request against the `main` branch.

## How the code is put together

- **Logic goes into Core, with a test.** A page or dialog binds to a view model and does little else. If you find yourself writing an `if` in a code-behind file, it probably belongs in the view model.
- **Nothing is looked up, everything is handed in.** Classes get what they need through their constructor. `App.xaml.cs` is the one place that decides which of them exist.
- **Administrator rights are for a single change.** The app never needs them to start or to show something. What needs them goes through `ServiceCommands`, which tries without them first and otherwise has a second copy of the app carry out that one command. That copy takes nothing but a `ServiceCommand` it can read completely, and answers with its exit code alone. Do not give it a file, a pipe or anything else that a process without those rights could have prepared.
- **Every text the user sees is in `src/FluentServices/Strings/<language>/Resources.resw`, in all four languages.** Code reads it with `Loc.Get("Some.Key")`, XAML with `{x:Bind l:Loc.Get('Some.Key')}`. The dots in a key are a path: next to `Some.Key` there can be no `Some.Key.More`, or the app stops building on Windows. The tests check the four files against each other, so run them after adding texts.
- **A switch, check box or list in a list row is bound both ways to its row**, never handled through an event that looks up "the current row". Lists reuse their rows, and an event raised while a row changes hands ends up changing the wrong item.
- **Formatting and naming** are described in `.editorconfig`; your editor applies most of it by itself.

## Bug Reports and Feature Requests

Please use the provided GitHub Issue templates. Fill them out completely. We cannot fix a bug if your entire report is "it crashed".

## Publishing a release

This project uses [Velopack](https://velopack.io/) for installers and auto-updates. `.github/workflows/release.yml` does everything up to a **draft** GitHub Release, which you review and publish.

**To release:**

1. Set `<Version>` in `src/FluentServices/FluentServices.csproj`. The workflow builds with the version of the tag whatever that file says, but a build on your own machine calls itself what is written there.
2. Write the release notes as `.github/release-notes/V1.X.X.md`, named exactly like the tag. A first line like `# V1.X.X - The "..." Update` becomes the title of the release. Without that file the draft gets GitHub's list of the merged pull requests instead, and the tag as its title.
3. Push the tag `V1.X.X`. Or start the workflow by hand ("Run workflow") on the branch you release from, type the version and tick **draft**: publishing that draft creates the tag on the commit the workflow ran on. (That new tag starts the workflow once more; it sees that the release is published and does nothing.)

The workflow builds both architectures with that version and packs them. Before it makes the draft, it checks on fresh machines that:

- **the installer works without its dialogs.** The x64 MSI installs silently, the installed app answers `--list`, and uninstalling removes the app. The user's files in `%LOCALAPPDATA%\TRGamer-tech\FluentServices` stay. An app that started with Windows no longer does after the uninstall, and does again after a reinstallation: that is how a newer installer replaces this one, and it shows that the app does its part when the installer starts it for a moment.
- **the installer can take the place of an older version.** That is what everyone with a downloaded MSI does. The older version is installed for all users and for one user, on x64 and ARM64, and left running while the new MSI is installed over it. Afterwards every file of the app has to be there, the app has to open its window, and the user's settings have to be in place. The older version is the latest release, once there is one, and a stand-in: the same app as 0.9.0, whose own files have a file version beyond any real one. Windows Installer would leave out exactly those files if the installer were not completed.
- **an installed older version gets to the new one.** Both update feeds name exactly the package that is attached, with its size and hashes. Then the stand-in is installed, once for one user and once for all users, and the new package is applied the way the app's updater does it. The app has to have the new version and answer `--list`, Windows has to list that version as installed, the settings have to be what they were, and uninstalling has to leave them alone but take the downloaded update along. An update for all users is applied from the user's profile, where the app downloads it to if it may not change its own folder. Every file of the app has to have the access rights afterwards that the installer gives it, so that only administrators can change it. And once the updated app runs, it has to delete the package it was updated with.

Only if all of that works does it create the draft and attach the files.

The notes of the draft end with a table, "Artifacts and Hashes", of the SHA-256 of the four downloads. The workflow writes it from the very files it attaches, so leave it out of your notes file.

> **Never edit that table by hand, and never replace a file of a release by hand.** Then the notes advertise hashes that match none of the downloads. Change what has to change in the repository and run the workflow again for the same version: as long as the release is a draft, it replaces every file and rewrites the notes and the table. The title comes from the first line of the notes file; a draft whose notes file has no such line keeps the title it has. A published release it refuses to touch. Its files are what people have downloaded, so a fix for it is a new version.

The draft contains, and has to keep, exactly these files:

| File | What it is for |
|------|----------------|
| `Setup-x64.msi`, `Setup-arm64.msi` | The installers. The user chooses between "per user" and "machine-wide" when installing. |
| `Portable-x64.zip`, `Portable-arm64.zip` | The app without an installer. |
| `releases.win-x64.json`, `releases.win-arm64.json` | Tell an installed app that there is an update. |
| `FluentServices-1.X.X-win-x64-full.nupkg`, `...-win-arm64-full.nupkg` | What an installed app downloads to update itself. |

Without the last two kinds, auto-update silently does nothing. The names matter too: the README links to the installers and zips by name, and the updater looks for the other files under the names Velopack gave them.

**One thing is left to try by hand after publishing.** An installed app only finds releases that are published and not marked as a pre-release, so no check before that can make an older version download anything. Install the version before this one, let it find the update, and see it arrive: once installed for you alone and once for all users, where Windows has to ask for administrator rights. For the same reason, publish as a normal release: the updater passes over a pre-release. The first release has no version before it, so this starts with the second.

What else the checks leave open: the app's own way of updating is only tried with the x64 files. Of the ARM64 files the checks compare the feed with its package.

To try the packaging out without releasing anything, start the workflow by hand and leave **draft** unticked. It runs the same checks and keeps the files as artifacts of the run.

Three things the workflow settles that are easy to get wrong by hand:

- It completes the installer after packing it, with `packaging/Complete-Setup.ps1`. The MSI as Velopack's command line tool leaves it can lose files of the app when it replaces an older version. The script says how that comes about, and what it changes.
- It pins the version of Velopack's command line tool (`VPK_VERSION` in the workflow). Change it together with the `Velopack` package the app references.
- It builds both architectures on an x64 machine. The tools Velopack uses to build the MSI are x64 programs and do not start on ARM64.

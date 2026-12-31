<picture>
  <source media="(prefers-color-scheme: dark)" srcset="Assets/Logo-dark.png">
  <img src="Assets/Logo.png" alt="FluentServices logo" width="460">
</picture>

FluentServices is a Windows app for the services of Windows: the programs that work in the
background, also while nobody is signed in. It shows what each of them is doing, starts and stops
them, sets when they start and what happens when they fail, and reads in the event log what became
of them. Built with WinUI 3 and .NET 10.

The website is [fs.schmidtbit.ch](https://fs.schmidtbit.ch), with the downloads, a guide and a fuse box
to play with.

It is the sibling of [FluentTaskScheduler](https://github.com/TRGamer-tech/FluentTaskScheduler), the
same kind of app for scheduled tasks. If you know one of them, you know your way around the other.

> [!IMPORTANT]
> **AI Development Disclaimer**: This application was developed primarily with the assistance of Artificial Intelligence. Users should be aware that AI-generated code may contain unforeseen bugs, logic errors, or security vulnerabilities. Stopping or disabling the wrong service can take parts of Windows down with it, so please try things out where that does no harm. The developer assumes no responsibility for any system instability or data loss resulting from the use of this software.

### Donate on Buy me a coffee
If you like what this project is for, I would really appreciate a (optional!) donation:
<br><a href="https://buymeacoffee.com/t.r.g"><img src="/Assets/yellow.png" alt="Buy Me a Coffee Donation Link" width="auto" height="75"></a>

## Screenshots

<p align="center">
  <img src="Assets/1-Overview.png" width="400" alt="The pinned services">
  <img src="Assets/2-Dashboard.png" width="400" alt="Dashboard">
</p>
<p align="center">
  <img src="Assets/3-Details.png" width="400" alt="The details of a service with its history">
  <img src="Assets/4-Startup-And-Recovery.png" width="400" alt="Startup type and recovery">
</p>
<p align="center">
  <img src="Assets/5-Restart.png" width="400" alt="The question before a restart, naming the services that depend on this one">
  <img src="Assets/6-Search.png" width="400" alt="Searching all services">
</p>
<p align="center">
  <img src="Assets/7-Settings.png" width="400" alt="Settings">
</p>

The pictures come from the machine that builds the app. It runs Windows Server, which keeps a longer
history of its services than Windows 10 and 11 do (see [Details](#details)).

## Installation

The app runs on Windows 10 version 1809 (build 17763) or later, on x64 and ARM64. It brings its own
.NET runtime and Windows App SDK, so nothing else has to be installed.

Each release on the [releases page](https://github.com/TRGamer-tech/FluentServices/releases)
offers two downloads per architecture (x64 and ARM64). The other files there are the update feed
that the app's updater reads.
- **Setup MSI**: an installer. You choose whether it installs the app for you alone or for all
  users.
- **Portable ZIP**: unpack it anywhere and start `FluentServices.exe`, which starts the app in
  the `current` folder next to it. Keep the whole folder.

Both look for a new release each time the app starts, download it and ask whether to restart to
install it. If that fails, for example because the computer is not online yet, they try again after a
minute, ten minutes and an hour. Settings, About has a button for the same check. If the app is
installed for all users, Windows asks for administrator rights before the update is installed.

## What it does

### The list
- All services of the computer, or some of them: those you pinned, those that should be running and
  are not, and those that are not from Microsoft. Drivers are left out.
- A row shows the service's name, what it is for, what it is doing and when it starts. A yellow
  triangle marks a service that starts with Windows and is stopped all the same. In the first
  minutes after Windows started, services it has not got round to yet do not count.
- Start, stop, restart and pin a service with the buttons in its row. A right-click or the menu key
  also pauses and resumes services that can be paused, changes the startup type and copies the name.
- Select several services to start, stop, restart or pin them at once, or to change their startup
  type.
- Search by name, description, program or process number. The process number is the one Task Manager
  shows, so this also answers which services are in a certain `svchost.exe`. Folders and
  arguments of a program only count when you type a path, with a backslash in it.
- Show only services that are running, stopped or paused, or only those with a certain startup type.
- Sort by name, status, startup type or account. Choosing the same order again reverses it.
- The list looks at the services every two seconds while a window is open. What other programs
  start, stop, install or remove shows up by itself. A startup type that another program changed
  shows after `F5`.
- Export what the list shows as a CSV file.

Before a service is stopped, restarted or disabled, the app asks. A setting switches that off, with
one exception: if other running services depend on a service that is stopped or restarted, the app
always asks and names them. They have to be stopped as well, and a restart brings them back in the
right order. What you save under [Startup and recovery](#startup-and-recovery) is not asked about again.

Some services have a badge. "Per user" is the copy of a service that Windows makes for each user who
signs in; what you change about it is gone after the next sign-in. "Unreadable" is a service that
Windows does not let the app look into.

### Pinned services
Out of some 300 services only a few matter to you. Pin those. The app then
- lists them in a view and on the dashboard of their own;
- tells you when one of them stops without you having stopped it in the app, and when it runs again.
  One that is back within a few seconds is not worth a notification;
- shows on its icon in the notification area how many of them are down. Only services that start
  with Windows count;
- starts and stops them from the menu of that icon.

### Details
Clicking a service opens its details:
- what it is doing, in which process, and the error it ended with if there was one;
- its startup type, and whether Windows also starts it on certain events ("trigger start");
- the account it runs as;
- the program and who made it. For a service inside `svchost.exe` that is the library with the
  service in it;
- the services it depends on and those that depend on it;
- its history from the event log for today, the last 7 or 30 days or all that Windows kept, up to
  the newest 500 events: crashes, failed starts, errors, changes of the startup type. Windows Server
  also writes down every start and stop, Windows 10 and 11 usually do not. The history can be saved
  as a CSV file or copied.

### Startup and recovery
- **Startup type**: automatic, automatic (delayed), manual or disabled.
- **Recovery**: what Windows does after the first failure, the second and every later one. It can
  restart the service after a delay, run a program or restart the computer. You also set after how
  many days Windows starts counting anew, and whether a service that ends with an error counts, or
  only one that crashes.

Saving writes only what you changed.

### Dashboard
- How many services there are and how many run, how many should be running and are not, how many of
  your pinned services run, and how many problems there were in the last seven days.
- Your pinned services, and the services that should be running. Some of those have simply done
  their work and ended, which is fine.
- A log of the newest 50 events of the last seven days, for all of them, the problems or the changes.

A click on a service or an event leads to the service in the list.

### Settings
- Theme: light, dark or that of Windows. The Mica backdrop where Windows supports it. A black
  background for OLED screens in the dark theme.
- Language: English, German, Japanese or Simplified Chinese. Without a choice, the app uses the
  Windows display language, or its own translation of the same language (German for Austrian
  German, Simplified Chinese for Traditional Chinese), and English otherwise. A new language applies
  at once.
- Smooth scrolling, on by default.
- Notifications about pinned services, on by default.
- Start with Windows, for your account.
- Close to tray, on by default: closing the window hides it in the notification area, and the app
  keeps running. Minimize to tray, off by default, does the same for minimizing.
- Confirm before stopping, on by default.
- Logging, on by default, with errors in a file of their own unless Separate log files is switched
  off. Links open the log files.
- Export and import of the settings as a JSON file.
- Data folder: where the app keeps its files, with a link that opens the folder.
- Delete app data: takes your settings, your pins and the logs off the computer and ends the app.
  Uninstalling does not do that. See [Where the app keeps its files](#where-the-app-keeps-its-files).
- About: the version, a check for updates, the release notes, the welcome tour, and links to the
  source code and to report a problem.

Starting the app a second time brings its window back instead of opening a second copy. The window
opens at the size it had last, and the list on the services you looked at last. A welcome tour comes
up at the first start, and the release notes of a new version after an update.

### Keyboard shortcuts

| Shortcut               | Action                                                |
| :--------------------- | :---------------------------------------------------- |
| `Ctrl + F`             | Go to the search box                                  |
| `Ctrl + Enter`         | Start the selected services                           |
| `Ctrl + Shift + Enter` | Stop the selected services                            |
| `Ctrl + R`             | Restart the selected services                         |
| `Ctrl + E`             | Change startup and recovery of the selected service   |
| `Ctrl + D`             | Pin the selected services, or take their pins off     |
| `F5`                   | Read everything again, also on the dashboard          |
| `F1`                   | Show the shortcut overview                            |

Those that change a service work while the list has the focus.

## Command line

`FluentServices.exe` in the `current` folder of the app answers these commands without opening
a window, so scripts can use it. In an installation for you alone that is
`%LOCALAPPDATA%\FluentServices\current\FluentServices.exe`, in the portable ZIP
`current\FluentServices.exe`. The `FluentServices.exe` one folder up, which the Start menu
and the portable ZIP start, only launches the app: it mixes log lines of its own into the answer, and
its exit code is 0 even when the command failed.

A service goes by its name (`Spooler`) or by the name people read (`"Print Spooler"`). The commands
work whether or not the app is open.

```powershell
$fs = "$env:LOCALAPPDATA\FluentServices\current\FluentServices.exe"

# All services as JSON: names, state, startup type, account, process and command line
& $fs --list

# Start, stop or restart services; more than one can be named
& $fs --start Spooler
& $fs --stop Spooler
& $fs --restart Spooler

# Stop or restart a service together with the running services that depend on it.
# Without this, the command names those you did not name yourself and does nothing.
& $fs --restart Spooler --with-dependents

# Pause a service that can be paused, and let it run on
& $fs --pause MyService
& $fs --resume MyService

# Change when it starts: automatic, delayed, manual or disabled
& $fs --set-startup Spooler manual

# Its history as CSV, newest event first (history.csv in the current folder unless a file is named)
& $fs --export-history Spooler --output "C:\logs\spooler.csv"

# The usage (also -h and /?)
& $fs --help
```

Commands that change a service need administrator rights. The command line never asks for them, as
a script has nobody to answer: without them it says so and fails.

The exit code is 0 on success, 1 when the command failed and 2 when it was not understood.

This program is a windowed program as well, and shells do not always wait for those: PowerShell
waits only when the output goes into a pipeline, and cmd only inside a batch file. Without waiting,
the answer appears after the next prompt or not at all, and `$LASTEXITCODE` still holds the code of
the command before. A variable or `>` alone is not enough either: `$services = & $fs --list` stays
empty, and so does the file of `& $fs --list > services.json`. In PowerShell, pass the output on:

```powershell
$services = & $fs --list | ConvertFrom-Json
& $fs --list | Set-Content services.json
& $fs --restart Spooler | Out-Host
if ($LASTEXITCODE -ne 0) { throw "The service was not restarted." }
```

## Administrator rights

The app starts without administrator rights, and looking at services needs none.

When you change a service, the app tries it without them first: an administrator can have allowed
you to control it. Only if Windows refuses does the app ask for administrator rights, for that one
change. A second copy of the app without a window then carries it out and ends. To be asked less
often, choose **Restart as Administrator** in the menu of the toolbar.

Windows protects a few services, such as those of Microsoft Defender, from administrators as well.
The app says so when it is refused.

## When the app is closed

Services do not need the app: they run as they are set up, and so does the recovery. The app has to
run for its notifications about pinned services. By default, closing the window leaves it running in
the notification area.

## What it leaves out

- The account of a service is shown but cannot be changed.
- Services cannot be installed or removed.
- It is about the computer it runs on. There is no connection to other computers.
- How far back a history goes is up to Windows. The System log has a limited size and overwrites its
  oldest entries.

## Where the app keeps its files

The app keeps its own files in `%LOCALAPPDATA%\TRGamer-tech\FluentServices`: the settings
(`settings.json`), with your pinned services in them, and the logs. The Data section of the settings
shows the path and opens the folder. The environment variable `FLUENTSERVICES_DATA` makes the app use
another folder instead. How a service is set up is kept by Windows, not by the app.

**Uninstalling leaves these files where they are**, and so does every update, so a later
installation finds your settings again. To take them off the computer as well, choose
**Delete App Data** in the Data section of the settings before you uninstall: it switches Start with
Windows off, deletes the files and ends the app. Deleting the folder by hand while the app is
closed does the same for the files; the portable ZIP has no uninstaller, so that is how a portable
copy is removed for good.

Logging is on by default and can be switched off in the settings. What the app does goes to
`App_Log.txt`. Its errors go to `Error_Log.txt` while the setting Separate log files is on (the
default), and to `App_Log.txt` when it is off. A crash is always written to `Crash_Log.txt`, also
with logging off. A log file that reaches 1 MB is continued in a new one, and only the two newest
files of each log are kept.

## Building from source

See [CONTRIBUTING](CONTRIBUTING.md).

## Technology

- [.NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) and [WinUI 3](https://learn.microsoft.com/windows/apps/winui/winui3/) (Windows App SDK)
- The [service functions of Windows](https://learn.microsoft.com/windows/win32/services/services) themselves, without a library in between
- [Velopack](https://velopack.io/) for the installer and the updates
- GitHub Actions builds the app for x64 and ARM64, and runs the unit tests, tests with real services
  and UI tests that drive the built app.

## License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.

# To Do:

1. **winget, Scoop and Chocolatey.** On purpose not done yet. FluentTaskScheduler has the manifests, the
   script that writes a release into them and a job in its release workflow; the installer here is
   the same kind, so that part can be taken over once the app is to go there.
2. **Try the first update by hand.** The updater only finds published releases, so nothing before
   the second release can show the whole way: V1.0.0 finds the next version, downloads it and
   restarts into it, once installed for one user and once for all users.
3. **Change the account of a service.** Left out so far: a password would have to get to the copy of
   the app that has administrator rights without another program being able to read it on the way.
   A command line, which is how that copy gets everything else, is no place for one.

# Changelog:

## [V1.0.1] - not published yet

### Updates and installation
- After an update of an app that is installed for all users, only administrators can change its
  files, as right after the installation.
- An update is also found when the computer was offline as the app started, or when a download
  stopped moving. The app tries again after a minute, ten minutes and an hour.
- A program opened from the app no longer keeps an update from being installed.
- Uninstalling an app that was installed for all users removes the updates it had downloaded.

### Services
- A service that is being restarted starts again although the app was closed in the middle of it.
- A pinned service that stops is reported whatever else the app is doing. One you stop in the app
  is not, however long it takes.
- Selected services stay selected when the sorted list changes its order.
- In the editor, Enter saves the number typed right before it, tabbing through the boxes for numbers
  changes nothing, and the startup type is the one the service has right now.
- The menu key and Shift+F10 open the menu of the selected service, and the keys of the list work at
  once for a service that the dashboard or the icon leads to.
- "All good", "Nothing is pinned yet" and "Nothing was recorded" are only said when that is known.
- Times in the history follow the time zone of Windows when it changes.
- The search for "0" no longer finds every service without a process.
- A message with a line for each of many services can be read to its end, and an error message goes
  away once the same thing has worked.
- An ampersand in the name of a service shows in the icon's menu.

### Command line
- In a command for several services, one that fails no longer spoils it for the others, and none is
  restarted twice because another one needed it.
- `--list` answers although a service is removed at that moment or cannot be read.

### Settings and windows
- Settings that cannot be read when the app starts, as another program has the file open, are no
  longer replaced by the defaults. They apply as soon as they can be read.
- A power cut right after a change no longer costs you all settings.
- Importing settings changes only what the file mentions.
- A window that is asked for comes to the front, on a display that is there, and the app ends with
  all of its windows, also when there are three or more.

### Speed
- The app starts faster. On the computers that build it, the list can be used after 0.8 instead of
  1.1 seconds with an x64 processor, and after 0.6 instead of 0.8 with ARM64.
- A service that starts or stops at once no longer keeps the app waiting for 200 ms.
- Pinning many services at once no longer makes the window wait.

### Memory and disk space
- The details of a service leave the memory when you close them. V1.0.0 kept all that were opened,
  with their history, for as long as the app ran.
- A second window that is closed for good leaves the memory as well. Each of them left about 30 MB.
- The package an update came in is deleted once the update is installed. It took over 70 MB of the
  disk.
- The app takes 182 MB of the disk instead of 175, and the downloads are up to 2 MB bigger. The
  faster start needs 17 MB more, and 9 MB of that is saved elsewhere: the app comes without files
  that only a debugger reads, and without the texts of WinUI in 82 languages that it does not speak.

## [V1.0.0] - 2026-12-24

The first version. What it does is in the README and in `.github/release-notes/V1.0.0.md`.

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

## [V1.0.0] - not published yet

The first version. What it does is in the README and in `.github/release-notes/V1.0.0.md`.

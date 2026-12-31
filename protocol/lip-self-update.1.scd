lip-self-update(1)

# NAME

lip-self-update - update lip itself to its latest release

# SYNOPSIS

```
lip self-update [--check] [-h | --help]
```

# DESCRIPTION

## Terms

- *running version*: The version that *lip -v* writes (*lip*(1), OPTIONS).
- *installation directory*: The directory that holds the executable file of the running *lip*.
- *installation kind*: How *lip* was installed: *"msi"* (by the Windows Installer package *lip-<version>-<platform>.msi*), or *"portable"* (from a portable archive, or any other way). It is the member *kind* of *install.json* in the installation directory (FILES); without that file, it is *"portable"*.
- *installation scope*: For the installation kind *"msi"*, whom the package installed *lip* for: *"user"*, the user that installed it, or *"machine"*, every user. It is the member *scope* of *install.json*; without that member, it is *"machine"*.
- *platform of lip*: The platform (*lip-package*(7)) of the system *lip* runs on: *win-*, *linux-* or *osx-*, followed by *x64* or *arm64*, by the operating system and the processor architecture of the running process. On another system, *lip self-update* fails before it changes anything.
- *release*: A version tag of the remote repository *github.com/LiteLDev/lip* (*lip-package*(7), "Remote repositories"), whose refs *lip* reads as it reads those of any remote repository; the version of the tag is the version of the release. Tags of any other form are ignored.
- *asset*: A file of a release of version V, named N. It is downloaded with an HTTPS GET of *https://github.com/LiteLDev/lip/releases/download/vV/N*, following redirects, through *github\_proxy* as *config.toml*(5) defines.
- *latest release*: Of the releases whose version is not a pre-release version, or of all releases when the running version is a pre-release version, the one with the highest version by SemVer precedence.

## Checking

*lip self-update* first finds the latest release. When there is none, or its version does not have a higher precedence than the running version, *lip self-update* writes a message that *lip* is up to date, and changes nothing.

## Updating

Otherwise, without *--check*, *lip self-update* updates *lip* to the latest release, of version V, in these steps:

. It reads the installation kind and scope. When *install.json* exists and is not a JSON file whose value is a JSON object with the member *kind* of value *"msi"*, and either no member *scope* or the member *scope* of value *"user"* or *"machine"*, it fails.
. The *update asset* is the asset of the latest release named:

[[ *Installation kind*
:[ *Update asset*
|  *"msi"*
:  *lip-V-<platform>.msi*
|  *"portable"* on Linux
:  *lip-V-<platform>.tar.xz*
|  *"portable"* on other systems
:  *lip-V-<platform>.zip*

	where *<platform>* is the platform of lip. When the installation kind is *"msi"* and *lip* does not run on Windows, it fails.
. It downloads the update asset. When the download fails, among others because the latest release has no update asset, it fails.
. It installs the update asset, by the installation kind:
	- *"msi"*: it starts the Windows Installer with the package, without a user interface: elevated, as administrator, when the installation scope is *"machine"*, and as the user that runs *lip* when it is *"user"*. When the user declines the elevation, or the installer does not start, it fails; otherwise it writes a message that the installer runs, and exits with code 0 without waiting for the installer to end. The installer replaces *lip* in the installation directory.
	- *"portable"*: it replaces each file of the installation directory that the archive has by that of the archive, and adds the others. It replaces all of them or, when it fails, none.

Files of the installation directory that are not in the archive are kept, and a failure changes no file of the installation directory.

## Starting

A portable update may leave replaced files beside the new ones, such as the executable of a *lip* that was running, under names that end in *.old*. *lip* deletes that of its executable when it starts, if it can.

# OPTIONS

- *--check*: Only finds the latest release. When it would update *lip*, the result is the version of the latest release, followed by a line break; otherwise the result is empty. *lip self-update --check* changes nothing.

# EXIT STATUS

See *lip*(1), EXIT STATUS.

# ENVIRONMENT

See *lip*(1), ENVIRONMENT.

# FILES

- *install.json* in the installation directory: a JSON file, *{"kind": "msi", "scope": "user"}* or *{"kind": "msi", "scope": "machine"}*; the Windows installer of earlier versions wrote *{"kind": "msi"}*. The Windows installer writes it; *lip* never writes it.

# EXAMPLES

```
lip self-update --check
lip self-update
```

# SEE ALSO

*lip*(1), *config.toml*(5), *lip-userspace*(7)

# lip-uri(7)

## NAME

lip-uri - links and files that open the interface to install a package

## SYNOPSIS

```
levimc://install/<module path>[?<parameter>[&<parameter>]...][#<fragment>]
lip --uri <link>
lip --open <file>
```

## DESCRIPTION

A **link** is a URI ([RFC 3986]) of the scheme `levimc`, such as one of a web page, that asks `lip` to install a remote repository ([lip-package(7), "Sources"](lip-package.md#sources)) into a workspace that the user chooses. For example:

```
levimc://install/github.com/IceBlcokMC/PLand?variant=headless&version=0.26.1&side=server
```

A link only opens the interface ([lip-tui(1)]): it installs nothing until the user confirms the operation there ("Opening a link"). The program that opens the link, and the web page that holds it, choose neither the workspace nor anything else than the package.

LeviLauncher and LeviLauncher for Android read the links of the same scheme with the same grammar: a link names the side of the game that the package is for ("Reading a link"), and `lip` installs only the packages of the server ("Opening a link of the client").

### Reading a link

A link is read as follows; a link that one of these rules rejects is **invalid**.

1. It has at most 2048 characters, each of them one that RFC 3986 allows in a URI, every `%` starting a percent-encoded octet (`%` and two hexadecimal digits). The link is read as it is given: no character is removed from it first. So a link with white space, at its start or at its end too, such as a line break after it, is invalid.
2. It starts with `levimc://`, compared ASCII case-insensitively. A link of the scheme `lip`, which lip before this version read, is invalid.
3. The **fragment**, from the first `#` on, is not read. The **query** is what follows the first `?` before the fragment, and is empty when there is none.
4. The **action** is the text after `levimc://` up to the first `/`, `?` or `#`, compared ASCII case-insensitively. It must be `install`.
5. The **path** is the text after that `/` up to the query or the fragment, without one `/` at its end. It must not be empty. Its percent-encoded octets are decoded, and the octets read as UTF-8, which they must be. The **module path** is the result, its case kept. It must be a valid module path, as the location of a remote repository is ([lip-package(7), "Sources"](lip-package.md#sources)); so it is not a URL, a local path or a package argument with a variant or a ref, and its first element, the host, has no uppercase letter. There is no shorthand: `levimc://install/LeviLamina` is invalid.
6. The query is split at each `&` into **parameters**, empty ones left out. A parameter is a name, and a value after its first `=`, or the empty value without one. The name and the value are decoded as in rule 5; `+` is itself, not a space. These parameters are read, and every other one is not:
   - `version`: The version to install, a SemVer version written without a leading `v`, as the ref `<version>` of a remote repository is ([lip-package(7), "Sources"](lip-package.md#sources)). A branch, a tag or a commit (`branch:`, `tag:`, `rev:`) is invalid. Without it, or with the empty value, the link names no version.
   - `variant`: The variant to install, valid as the variant of a source is ([lip-package(7), "Sources"](lip-package.md#sources)). Without it, or with the empty value, the link names the default variant.
   - `side`: The side of the game that the package is for: `server` or `client`, compared case-sensitively; any other value, the empty one included, is invalid. Without it, the link names the side of the program that reads it, for `lip` the server.

   A link that has `version`, `variant` or `side` more than once is invalid.

The **package argument of a link** is its module path, followed by `#` and its variant unless it names the default variant, followed by `@` and its version when it names one. It is a remote repository, never a URL or a local path, which only a command line installs.

### Writing a link

The **canonical form** of a link that names the module path M, optionally a variant R other than the default variant, a version V, and a side S, is `levimc://install/` followed by M, then, when it names any of R, V and S, by `?` and the parameters `variant=R`, `version=V` and `side=S` that it names, in this order, separated by `&`. Reading a link does not depend on the order of its parameters ("Reading a link"); only writing one does. For example:

```
levimc://install/github.com/IceBlcokMC/PLand?variant=headless&version=0.26.1&side=server
levimc://install/github.com/a/b?variant=lua%2Fsub&version=1.0.0-rc.1%2Bbuild.5
```

M is written as it is: a valid module path has no character that needs to be percent-encoded. In R, V and S, each octet of the UTF-8 encoding of the value other than an ASCII letter, a digit, `-`, `.`, `_` and `~` is written percent-encoded, as `%` and two uppercase hexadecimal digits: so `+` is written `%2B`, and `/` is written `%2F`.

A program that writes a link, such as levimc.org, LeviLauncher and LeviLauncher for Android, writes it in its canonical form. A link written so is valid, and "Reading a link" reads from it the module path, the version, the variant and the side that it names; the canonical form of a valid link is that of the module path, the version, the variant and the side that it names. A link that names no side asks the program that reads it to install for its own side ("Reading a link", rule 6).

### Opening a link

`lip --uri <link>` opens the link `<link>`: it runs the interface as `lip` without arguments does ([lip(1), OPTIONS](lip.md#options)), with these differences:

1. When `<link>` is invalid, or the standard input or the standard output of `lip` is not a terminal, `lip` writes a message to standard error and exits with a non-zero code, before it runs the interface. On Windows, when no other process shares its console, it then waits for the user to press a key before it exits, so that the message stays on the screen.
2. `lip` does not add its working directory to the workspace list ([lip-tui(1), "Workspaces"](lip-tui.md#workspaces)), and does not select it: it selects the last workspace of the list. When the list is empty, no workspace of the list is selected.
3. The interface asks the user, before anything else, whether to install the package argument of the link. It shows the package argument, and what the catalogue ([lip-catalog(7)]) says of the mod whose `id` is the module path, compared as package names are: its name, its author, the latest version when the link names none, and the packages that the version and the variant need. It shows the selected workspace, which the user may change there as "Workspaces" allows, or that no workspace of the list is selected.
4. When the catalogue lists no such mod, or cannot be read, the interface says so as a warning, and the choice that is selected at first is to install nothing. When the link names a version that the catalogue does not list for the mod, it says so too. `lip` still lets the user install the package: a link names a remote repository, which a user may install with `lip install` all the same.
5. When the user confirms, while a workspace of the workspace list is selected, `lip` carries out `lip install` of the package argument of the link in the selected workspace, as [lip-tui(1), "Commands"](lip-tui.md#commands) defines; the user applies or cancels its plan as for every workspace operation of the interface. When the selected workspace has no game, the interface offers to set up its server instead, and installs nothing, unless the catalogue lists the mod as a modpack (one whose latest version is a modpack, [lip-package(7), "Resolution"](lip-package.md#resolution)), or lists a dependency of its latest version on `github.com/LiteLDev/bds`, or on `github.com/LiteLDev/LeviLamina` without a variant, compared ASCII case-insensitively, or lists in its `games` a version of the game that it runs on as a server ([lip-catalog(7), "Games"](lip-catalog.md#games)): then `lip` carries out `lip install` all the same, which sets up the workspace ([lip-install(1), "Setting up"](lip-install.md#setting-up)) and asks the user in the interface whether they accept the license of the game. When the user confirms while no workspace of the list is selected, `lip` installs nothing, and has the user choose one.
6. When the user declines, the interface goes on, and `lip` installs nothing.

### Opening a link of the client

When a valid link names the side `client`, `lip --uri <link>` does none of "Opening a link": it does not run the interface, and does not need its standard streams to be terminals. It hands the link to **LeviLauncher**, the launcher of the client, when it finds its executable:

- the first file named `LeviLauncher.exe` on Windows, and `LeviLauncher` elsewhere, in the directories of the environment variable `PATH`, in order; otherwise
- on Windows, `%LOCALAPPDATA%\Programs\LeviLauncher\LeviLauncher.exe`, then `%ProgramFiles%\LeviLauncher\LeviLauncher.exe`; on macOS, `/Applications/LeviLauncher.app/Contents/MacOS/LeviLauncher`, then the same path below the home directory of the user; the first of them that is a regular file.

`lip` starts that executable with the two arguments `--uri` and `<link>`, as it was given, without waiting for it to exit, and exits with code 0. When it finds none, or cannot start it, it writes a message to standard error that the link is for the client, and that the user should install LeviLauncher, naming `https://levimc.org/LeviLauncher/`, and exits with a non-zero code, keeping the message on the screen as rule 1 of "Opening a link" defines.

`--uri` is an option only as the first of exactly two arguments; otherwise the arguments are read as [lip(1), "Arguments"](lip.md#arguments) defines.

### Opening a file

`lip --open <file>` opens the file `<file>`, such as one that the user opens in the file manager: it runs the interface as `lip --uri` does, with these differences:

1. When `<file>` names no regular file, or the standard input or the standard output of `lip` is not a terminal, `lip` writes a message to standard error and exits with a non-zero code, before it runs the interface, as rule 1 of "Opening a link" defines. A relative `<file>` is relative to the working directory of `lip`.
2. `lip` selects a workspace as rule 2 of "Opening a link" defines.
3. When the name of `<file>` ends with `.mcmodpack`, compared ASCII case-insensitively, the interface adds a workspace from that modpack ([lip-tui(1), "Workspaces"](lip-tui.md#workspaces)), with `<file>` as the file that the user would choose: the user chooses the directory only. When the user cancels, nothing is added and nothing is installed.
4. Otherwise, such as for a `.mcmod`, `.mcpack`, `.mcaddon` or `.mcworld` file ([lip-package(7), "Local paths"](lip-package.md#local-paths)), the interface asks the user, before anything else, whether to install `<file>` into the selected workspace. It shows the absolute path of `<file>` and the selected workspace, which the user may change there as "Workspaces" allows, or that no workspace of the list is selected. When the user confirms while a workspace of the workspace list is selected, `lip` carries out `lip install <path>` in it, `<path>` the absolute path of `<file>`, as [lip-tui(1), "Commands"](lip-tui.md#commands) defines; when the selected workspace has no game, the interface offers to set up its server instead, and installs nothing. When the user confirms while no workspace of the list is selected, `lip` installs nothing, and has the user choose one. When the user declines, `lip` installs nothing.

`--open` is an option only as the first of exactly two arguments; otherwise the arguments are read as [lip(1), "Arguments"](lip.md#arguments) defines.

### Registration

The Windows Installer package of `lip` registers the URL scheme `levimc`, for the user or for every user, as it installs `lip` ([lip-self-update(1), "Terms"](lip-self-update.md#terms)), in the key `Software\Classes\levimc` of `HKEY_CURRENT_USER` or `HKEY_LOCAL_MACHINE`. LeviLauncher registers the same scheme; the program installed last opens the links, and hands those of the other side to the other program. The package does not register the scheme `lip`, and removes the key `Software\Classes\lip` that an earlier version of it wrote:

| Key | Value | Data |
|---|---|---|
| `Software\Classes\levimc` | (default) | `URL:levimc` |
| `Software\Classes\levimc` | `URL Protocol` | the empty string |
| `Software\Classes\levimc\DefaultIcon` | (default) | `"<directory>lip.exe",0` |
| `Software\Classes\levimc\shell\open\command` | (default) | `"<directory>lip.exe" --uri "%1"` |

It registers too, below `Software\Classes` of the same root key, `lip` as a program that opens the files whose names end with `.<e>`, for each `<e>` of `mcmodpack`, `mcmod`, `mcpack`, `mcaddon` and `mcworld`, the extensions that LeviLauncher opens too:

| Key | Value | Data |
|---|---|---|
| `Software\Classes\.<e>\OpenWithProgids` | `lip.<e>` | the empty string |
| `Software\Classes\lip.<e>` | (default) | the name of the kind of file: `Levi Modpack`, `Levi Mod Package`, `Minecraft Pack`, `Minecraft Add-On` and `Minecraft World` |
| `Software\Classes\lip.<e>\DefaultIcon` | (default) | `"<directory>lip.exe",0` |
| `Software\Classes\lip.<e>\shell\open\command` | (default) | `"<directory>lip.exe" --open "%1"` |

`<directory>` is the installation directory, with a separator at its end. Windows starts `lip` with a console of its own when the user opens a link or such a file. Uninstalling the package removes these keys and values; it does not remove the keys `Software\Classes\.<e>`, which other programs may use. On Linux, `install.sh` ([install.sh(1), "Registration"](install.sh.md#registration)) registers the URL scheme `levimc` with a desktop entry; it registers no file. Elsewhere it registers no URL scheme and no file.

## EXIT STATUS

`lip --uri` and `lip --open` exit as the interface does ([lip-tui(1), EXIT STATUS](lip-tui.md#exit-status)), with a non-zero code in the cases of rule 1 of "Opening a link" and of "Opening a file", and, for a link of the client, as "Opening a link of the client" defines.

## SEE ALSO

[lip(1)](lip.md), [lip-tui(1)], [lip-install(1)](lip-install.md), [lip-package(7)](lip-package.md), [lip-catalog(7)]

[lip-tui(1)]: lip-tui.md
[lip-catalog(7)]: lip-catalog.md
[RFC 3986]: https://www.rfc-editor.org/info/rfc3986

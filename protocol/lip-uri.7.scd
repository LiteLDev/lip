lip-uri(7)

# NAME

lip-uri - links and files that open the interface to install a package

# SYNOPSIS

```
levimc://install/<module path>[?<parameter>[&<parameter>]...][#<fragment>]
lip --uri <link>
lip --open <file>
```

# DESCRIPTION

A *link* is a URI (RFC 3986 <https://www.rfc-editor.org/info/rfc3986>) of the scheme *levimc*, such as one of a web page, that asks *lip* to install a remote repository (*lip-package*(7), "Sources") into a workspace that the user chooses. For example:

```
levimc://install/github.com/IceBlcokMC/PLand?variant=headless&version=0.26.1&side=server
```

A link chooses the package and nothing else, and installs nothing until the user confirms ("Opening a link"). LeviLauncher and LeviLauncher for Android read the same links.

## Reading a link

A link is read as follows; a link that one of these rules rejects is *invalid*.

. It has at most 2048 characters, each of them one that RFC 3986 allows in a URI, every *%* starting a percent-encoded octet (*%* and two hexadecimal digits). White space is not removed first: a link with any, such as a line break at its end, is invalid.
. It starts with *levimc://*, compared ASCII case-insensitively. A link of the scheme *lip*, which lip before this version read, is invalid.
. The *fragment*, from the first *#* on, is not read. The *query* is what follows the first *?* before the fragment, and is empty when there is none.
. The *action* is the text after *levimc://* up to the first */*, *?* or *#*, compared ASCII case-insensitively. It must be *install*.
. The *path* is the text after that */* up to the query or the fragment, without one */* at its end. It must not be empty. Its percent-encoded octets are decoded, and the octets read as UTF-8, which they must be. The *module path* is the result, its case kept. It must be a valid module path, as the location of a remote repository is (*lip-package*(7), "Sources"). There is no shorthand: *levimc://install/LeviLamina* is invalid.
. The query is split at each *&* into *parameters*, empty ones left out. A parameter is a name, and a value after its first *=*, or the empty value without one. The name and the value are decoded as in rule 5; *+* is itself, not a space. These parameters are read, and every other one is not:
	- *version*: The version to install, a SemVer version written without a leading *v*, as the ref *<version>* of a remote repository is (*lip-package*(7), "Sources"). A branch, a tag or a commit (*branch:*, *tag:*, *rev:*) is invalid. Without it, or with the empty value, the link names no version.
	- *variant*: The variant to install, valid as the variant of a source is (*lip-package*(7), "Sources"). Without it, or with the empty value, the link names the default variant.
	- *side*: The side of the game that the package is for: *server* or *client*, compared case-sensitively; any other value, the empty one included, is invalid. Without it, the link names the side of the program that reads it, for *lip* the server.

	A link that has *version*, *variant* or *side* more than once is invalid.

The *package argument of a link* is its module path, followed by *#* and its variant unless it names the default variant, followed by *@* and its version when it names one.

## Writing a link

The *canonical form* of a link that names the module path M, optionally a variant R other than the default variant, a version V, and a side S, is *levimc://install/* followed by M, then, when it names any of R, V and S, by *?* and the parameters *variant=R*, *version=V* and *side=S* that it names, in this order, separated by *&*. For example:

```
levimc://install/github.com/IceBlcokMC/PLand?variant=headless&version=0.26.1&side=server
levimc://install/github.com/a/b?variant=lua%2Fsub&version=1.0.0-rc.1%2Bbuild.5
```

M is written as it is. In R, V and S, each octet of the UTF-8 encoding of the value other than an ASCII letter, a digit, *-*, *.*, *\_* and *~* is written percent-encoded, as *%* and two uppercase hexadecimal digits: so *+* is written *%2B*, and */* is written *%2F*.

A program that writes a link writes it in its canonical form, and reading it gives the same module path, version, variant and side.

## Opening a link

*lip --uri <link>* opens the link *<link>*: it runs the interface as *lip* without arguments does (*lip*(1), OPTIONS), with these differences:

. When *<link>* is invalid, or the standard input or the standard output of *lip* is not a terminal, *lip* writes a message to standard error and exits with a non-zero code, before it runs the interface. On Windows, when no other process shares its console, it then waits for the user to press a key before it exits, so that the message stays on the screen.
. *lip* does not add its working directory to the workspace list (*lip-tui*(1), "Workspaces"), and does not select it: it selects the last workspace of the list. When the list is empty, no workspace of the list is selected.
. The interface asks the user, before anything else, whether to install the package argument of the link. It shows the package argument, and what the catalogue (*lip-catalog*(7)) says of the mod whose *id* is the module path, compared as package names are: its name, its author, the latest version when the link names none, and the packages that the version and the variant need. It shows the selected workspace, which the user may change there as "Workspaces" allows, or that no workspace of the list is selected.
. When the catalogue lists no such mod, or cannot be read, the interface says so as a warning, and the choice that is selected at first is to install nothing. When the link names a version that the catalogue does not list for the mod, it says so too. The user may still install the package.
. When the user confirms, while a workspace of the workspace list is selected, *lip* carries out *lip install* of the package argument of the link in the selected workspace, as *lip-tui*(1), "Commands" defines; the user applies or cancels its plan as for every workspace operation of the interface. When the selected workspace has no game, the interface offers to set up its server instead (*lip-tui*(1), "Server setup"), and installs nothing, unless the catalogue lists the mod as a modpack: then *lip* carries out *lip install* all the same, which sets up the workspace from the pack (*lip-install*(1), "Setting up"). When the user confirms while no workspace of the list is selected, *lip* installs nothing, and has the user choose one.
. When the user declines, the interface goes on, and *lip* installs nothing.

## Opening a link of the client

When a valid link names the side *client*, *lip --uri <link>* does none of "Opening a link": it does not run the interface, and does not need its standard streams to be terminals. It hands the link to *LeviLauncher*, the launcher of the client, when it finds its executable, in the directories of the environment variable *PATH*, or else where its installer puts it for the user or for every user.

*lip* starts that executable with the two arguments *--uri* and *<link>*, as it was given, without waiting for it to exit, and exits with code 0. When it finds none, or cannot start it, it writes a message to standard error that the link is for the client, and that the user should install LeviLauncher, naming *https://levimc.org/LeviLauncher/*, and exits with a non-zero code, keeping the message on the screen as rule 1 of "Opening a link" defines.

*--uri* is an option only as the first of exactly two arguments; otherwise the arguments are read as *lip*(1), "Arguments" defines.

## Opening a file

*lip --open <file>* opens the file *<file>*, such as one that the user opens in the file manager: it runs the interface as *lip --uri* does, with these differences:

. When *<file>* names no regular file, or the standard input or the standard output of *lip* is not a terminal, *lip* writes a message to standard error and exits with a non-zero code, before it runs the interface, as rule 1 of "Opening a link" defines. A relative *<file>* is relative to the working directory of *lip*.
. *lip* selects a workspace as rule 2 of "Opening a link" defines.
. When the name of *<file>* ends with *.mcmodpack*, compared ASCII case-insensitively, the interface adds a workspace from that modpack (*lip-tui*(1), "Workspaces"), with *<file>* as the file that the user would choose: the user chooses the directory only. When the user cancels, nothing is added and nothing is installed.
. Otherwise, such as for a *.mcmod*, *.mcpack*, *.mcaddon* or *.mcworld* file (*lip-package*(7), "Local paths"), the interface asks the user, before anything else, whether to install *<file>* into the selected workspace. It shows the absolute path of *<file>* and the selected workspace, as rule 3 of "Opening a link" does. When the user confirms or declines, it does as rules 5 and 6 of "Opening a link" define for a mod that is not a modpack, installing the absolute path of *<file>*.

*--open* is an option only as the first of exactly two arguments; otherwise the arguments are read as *lip*(1), "Arguments" defines.

## Registration

The Windows Installer package of *lip* registers, for the user or for every user, as it installs *lip* (*lip-self-update*(1), "Terms"):

- the URL scheme *levimc*, so that a link runs *lip --uri <link>*. LeviLauncher registers the same scheme; the program installed last opens the links, and hands those of the other side to the other program; and
- *lip* as one of the programs that open the files whose names end with *.mcmodpack*, *.mcmod*, *.mcpack*, *.mcaddon* and *.mcworld*, so that such a file runs *lip --open <file>*. It does not become their default program.

Uninstalling the package removes these registrations, and keeps those of other programs. The package does not register the scheme *lip*, and removes the registration that an earlier version made of it. On Linux, *install.sh* (*install.sh*(1), "Registration") registers the URL scheme *levimc*, and no file. Elsewhere *lip* is not registered.

# EXIT STATUS

*lip --uri* and *lip --open* exit as the interface does (*lip-tui*(1), EXIT STATUS), with a non-zero code in the cases of rule 1 of "Opening a link" and of "Opening a file", and, for a link of the client, as "Opening a link of the client" defines.

# SEE ALSO

*lip*(1), *lip-tui*(1), *lip-install*(1), *lip-package*(7), *lip-catalog*(7)

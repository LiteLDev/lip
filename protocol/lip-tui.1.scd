lip-tui(1)

# NAME

lip-tui - the interactive interface of lip

# SYNOPSIS

```
lip
```

# DESCRIPTION

The *interface* is what *lip* runs when it is started without an argument on a terminal (*lip*(1), OPTIONS), until the user quits it. What it shows, how the user controls it, and what *lip* writes to the terminal meanwhile, are not defined here. Every file that this page says *lip* writes is written atomically (*lip-protocol*(7), "Files").

## Language

The *interface language* is the language of the text of the interface itself: English, Simplified Chinese or Traditional Chinese. It is the value of *language* (*config.toml*(5), "User configuration") when *language* has a value, read as "GitHub reachability" reads the configuration; otherwise the client language; and English when there is no client language.

The *client language* is that of the first *locale* of the client (*lip-daemon*(1)) that names one:

- on Windows, the name of the display language of the user, such as *zh-CN*;
- elsewhere, the values of the environment variables *LC\_ALL*, *LC\_MESSAGES* and *LANG* that are not empty, in this order, each without what follows its first *.* or *@*, such as *zh\_CN* for *zh\_CN.UTF-8*.

The subtags of a locale are its parts between *-* and *\_*, compared ignoring case. A locale whose first subtag is *zh* names Traditional Chinese when none of its other subtags is *Hans* and one of them is *Hant*, *TW*, *HK* or *MO*, and Simplified Chinese otherwise. A locale whose first subtag is *en* names English. Any other locale names no language.

When the user changes *language* in the interface, the interface language follows at once. What a command says, such as its messages and its results, is not in the interface language.

## Workspaces

The *workspace list* is the JSON file (*lip-protocol*(7), "Files") *workspaces.json* in the state directory (*lip-userspace*(7)): an array of the absolute paths of directories, as strings, in the order they were added. A list that does not exist, or that is not a JSON array, is read as empty; an element that is not a string holding an absolute path, or that names the same directory as an element before it, is left out. The *canonical form* of an absolute path is the path with its *.* and *..* components resolved, on Windows with */* written as *\\*, and without a separator at its end unless it is a root. Two paths name the same directory when their canonical forms are equal, ignoring case on Windows. *lip* writes the canonical forms.

The interface has one *selected workspace* at a time. When it starts, *lip* adds its working directory to the end of the workspace list unless the list names it, and selects it; when it opens a link or a file, it does as *lip-uri*(7), "Opening a link" and *lip-uri*(7), "Opening a file" define instead. The user may then:

- select a workspace of the list;
- add a directory to the end of the list, unless the list names it, and select it: a directory that exists, or one that *lip* first creates, with its missing parents, when the user asks for a new one;
- add a workspace from a modpack: the user chooses a file whose name ends with *.mcmodpack* or *.zip*, compared ASCII case-insensitively, then a directory that exists and is empty, or one that *lip* first creates, with its missing parents; *lip* adds and selects that directory as above, then carries out *lip install <FILE>* in it as "Commands" defines, *<FILE>* the absolute path of the file. The directory stays in the list whether or not that command succeeds; and
- remove a workspace other than the selected one from the list, which changes no file in it.

Interfaces that run at the same time may change the list: all of their changes are kept.

## Server setup

The user may ask the interface to *set up* the server of the selected workspace, whether or not it has a game. The user then chooses, in this order:

. a game version G: a game version of a build hint of the builds list (*lip-package*(7), "The server") that step 2 offers a build for, offered with the versions that are not prereleases first, then the others, each from highest to lowest;
. a build B (*lip-setup*(1), "Terms"): *windows* is offered when the builds list has a build of G for *win-x64*, and *linux* when it has one for *linux-x64* and *lip* runs on Linux on x64. When one build only is offered, it is B, and the user is not asked; and
. when B is *windows*, the loader: a version V of the loader source (*lip-setup*(1), "Terms") among the versions that fit G, or no loader. The choice selected at first is the version of the loader that the workspace has, when it is among them, and otherwise no loader. When B is *linux*, the setup has no loader, and the user is not asked.

The *versions that fit* G are the versions of LeviLamina for G, as the file of LeviLamina in the catalogue ("Catalogue") tells them (*lip-catalog*(7), "Compatibility of the server"): those that are not prereleases first, each in the order of the file. When that file cannot be read, there are none, and the interface says why.

When the user has made these choices, *lip* carries out *lip setup --game G --build B* with *--loader levilamina@V* or *--no-loader* in the selected workspace, as "Commands" defines. When the user cancels before the last choice, nothing is carried out.

## GitHub reachability

When the interface starts, and *lip* sends the GitHub requests directly because *github\_proxy* is not configured and the user is not in mainland China (*config.toml*(5), "Region"), *lip* checks whether it reaches GitHub, while the interface goes on. Reading the configuration for this writes no file.

The *reachability check* asks GitHub, directly, for the repository of *lip*. It succeeds when GitHub answers with a success within 10 seconds; otherwise it fails. It is made at most once per start of the interface.

When the check fails, the interface asks the user how *lip* reaches GitHub, offering:

- *a proxy*: the user enters a URI. *lip* makes the check through it, and not directly when it fails. When that check succeeds, or when it fails and the user then asks to keep the proxy, *lip* sets *github\_proxy* to the URI, as *lip config set github\_proxy <URI>* does (*lip-config*(1)).
- *direct*: *lip* sets *github\_proxy* to the empty string, as *lip config set github\_proxy ""* does; *github\_proxy* is then configured, and the interface does not ask again.
- *later*: *lip* changes nothing, and asks again the next time the interface starts and the check fails.

The interface shows the value of *github\_proxy*, and, when it is not configured, whether *lip* uses the automatic proxy. The user may set it to a URI, to the empty string, or remove it, so that *lip* decides again by the region, as *lip config set* and *lip config delete* do.

## Commands

In the interface, the user asks for the commands of *lip*(1). *lip* carries out each of them as the page of the command defines for the arguments the user gives, with the selected workspace as its working directory, with these differences:

- A result, a message and help are shown in the interface, instead of being written to standard output or standard error as *lip*(1), "Output" defines.
- *lip pkg migrate* asks the user in the interface, and does not fail because a standard stream is not a terminal. The interface creates and edits *lip.toml* as "Package file" defines, instead of carrying out *lip pkg init*.
- When *<FILE>* exists, *lip pkg export* asks the user in the interface whether to replace it, instead of failing; when the user answers yes, the archive replaces *<FILE>* once it is written, and *<FILE>* is left as it was when the command fails.
- A setup (*lip-setup*(1)), by *lip setup* or *lip install*, asks the user in the interface whether they accept the license, unless the user gave *--accept-eula*, and does not fail because a standard stream is not a terminal. When the user applies a setup whose dry run named left out packages, that is their answer to whether to uninstall them.
- Preparing the system (*lip-workspace*(7), "System dependencies") asks the user in the interface whether to install Rosetta 2, unless the user gave *--accept-rosetta-license*, and does not fail because a standard stream is not a terminal.
- A command that fails does not end the interface.
- *lip run* is carried out as "Server" defines.

Before a workspace operation, *lip* may carry out the same command as a dry run (*lip*(1), "Dry run"). The operation that the user then asks for may use what that dry run read from the network, but decides from the workspace as it is then.

While the server of the selected workspace runs ("Server"), the interface carries out no *lip setup*, *lip install*, *lip uninstall* or *lip update* for it.

When the user cancels a workspace operation in the interface while it changes the workspace, the operation is cancelled and undone (*lip-workspace*(7), "Atomicity", rule 2).

## Package file

The user may ask the interface to create the package file *lip.toml* (*lip.toml*(5)) of the selected workspace when it has none, and to edit it when it has one. *lip* reads a *lip.toml* that exists as a TOML file (*lip-protocol*(7), "Files"), and the interface does not let the user edit one that is not a TOML file, or in which a key that *lip.toml*(5), "Keys" describes holds a value of another type than the one it states.

While the user edits it, *lip* may read, for each dependency, the versions and the names that its source or the catalogue has for it, writing no file outside the cache.

*lip* writes *lip.toml* only when the user saves it and then confirms. What it writes is a TOML file whose value is that of the file it read, or an empty object when there was none, with *format* set to *4* and each key that lip.toml(5) describes set to the value the user gave it, or removed when the user removed it; every other key keeps its value. An optional string that the user leaves empty, and an empty string in *info.tags*, *urls*, *preserve*, *purge* or *hooks*, are not written. *lip* saves no *lip.toml* that is not a valid package file. When *lip.toml* changed after *lip* read it, *lip* writes it only when the user confirms once more. Whether comments are kept is not defined here.

## Server

The server that the user starts in the interface is the managed server of the selected workspace (*lip-run*(1), "Managed servers"): *lip* starts it as *lip run --managed --detach* would, with the selected workspace as its working directory and the environment variables of the client of the interface, unless it runs already. The questions and the failures are shown in the interface.

The interface is attached to the managed server of the selected workspace, whoever started it (*lip-run*(1), "Attaching"): it shows its state and its output, gives it the lines that the user enters, and asks *lip* to stop (*lip-run*(1), "Stopping") each time the user asks it to stop the server. It shows, for each workspace of the workspace list, whether its managed server runs.

For "Commands" and "Configuration", the server of a workspace *runs* while its managed server runs, or while a process holds the server lock of the workspace (*lip-workspace*(7), "Server lock"), as a *lip run* that is not managed does.

Quitting the interface does not stop a managed server. When the server exits, the interface goes on.

When *lip* itself carries out the interface (*lip-daemon*(1), "Fallback"), the servers that it starts are not managed servers: *lip* runs them as above, in its own process, and when the user quits the interface while any of them runs, *lip* is asked to stop for each, and the interface ends once they have all exited. Each time the user quits the interface again meanwhile, *lip* is asked to stop again for each that runs.

## Configuration

The interface shows the *configuration files* of the selected workspace, and lets the user edit them:

- *server.properties*, *allowlist.json* and *permissions.json* at the workspace root, the files of the server; and
- the configuration files of each installed mod (*lip-workspace*(7), "Terms"), found in its mod directory *mods/<mod name>/*: the regular files in it whose names end in *.json* or *.toml*, below its directory *config/* at any depth, and *config.json* and *config.toml* directly in it.

A configuration file that does not exist is not created, except *allowlist.json* and *permissions.json*, which *lip* reads as the empty array *[]* when they do not exist. The server and the mods should create their files when the server first starts.

*lip* writes a configuration file only when the user saves the changes they made to it. A change takes effect when the server is next started.

While the server of the selected workspace runs ("Server"), the interface does not save *server.properties*, *allowlist.json* or *permissions.json*. It saves the configuration files of the mods all the same.

A *property* of *server.properties* is a line of it that does not start with *#* and contains *=*: its key is the text before the first *=*, without the spaces around it, and its value the text after that *=*. Saving *server.properties* replaces the value of each property that the user changed, and changes no other character of the file.

*allowlist.json*, *permissions.json*, and a configuration file of a mod whose name ends in *.json*, are read as JSON <https://www.rfc-editor.org/info/rfc8259> texts in UTF-8 that may contain comments (*//* to the end of the line, and */\** to *\*/*) and a comma after the last member of an object or the last element of an array. Saving one writes it as a JSON file (*lip-protocol*(7), "Files") holding the value read with the user's changes, the members of each object in the order they were read in and the members the user added after them. The file written holds no comments.

A configuration file of a mod whose name ends in *.toml* is read as a TOML file (*lip-protocol*(7), "Files"), and a value that the user gives in it is not null, which TOML cannot hold. Saving one changes its text only where the value saved differs from the value read: every other character of the file, its comments included, stays as it is. When the value saved cannot be written so, the file is written whole as a TOML file holding that value; it then holds no comments.

A configuration file that *lip* cannot read as this section defines is shown, and is not written.

*Schemas*

A configuration file of a mod may have a *schema*, a JSON Schema <https://json-schema.org/specification> that describes its value. Its *schema reference* is:

- in a *.json* file, the value of the member *$schema* of the object that the file holds, when it is a string;
- in a *.toml* file, the rest of the first line that starts with *#:schema* among the comment lines and blank lines that start the file, without the spaces around it, as Taplo <https://taplo.tamasfe.dev/> reads it; without one, the value of the top-level key *$schema*, when it is a string;
- otherwise, when the directory of the file has a regular file *<stem>.schema.json*, *<stem>* the name of the file without its last extension, that name.

A reference that starts with *https://* is a URL. *lip* gets it whatever *github\_proxy* (*config.toml*(5)) is, and, when it cannot, uses the copy that the cache has of it (*lip-userspace*(7), "Cache"). Any other reference is a relative reference (RFC 3986 <https://www.rfc-editor.org/info/rfc3986>), resolved against the file; it is used when it names a regular file in the mod directory, and not otherwise. A reference of another scheme, such as *http:* or *file:*, is not used.

A schema is a JSON file (*lip-protocol*(7), "Files") holding a JSON Schema of draft-07, 2019-09 or 2020-12, by its own *$schema*, and of 2020-12 without one. A reference in it (*$ref*) is resolved against the URI of the schema as its draft defines, and the schema that it names is got as above: a URL, or a file in the mod directory. A schema that cannot be got or read, or that a reference of which cannot be, is not used: the file is edited as without a schema, and the interface says why.

With a schema, the value of the file (for a *.toml* file, the JSON value it represents) is validated against it. The interface shows, for a value, the annotations *title* and *description* that the schema gives to its location, and marks a value at whose location, or below it, the validation gives an error. A change that the user makes is not taken when, with it, the validation gives an error at the location of the value changed, or below it, that it does not give without it; for a value added to an array or removed from it, at the location of the array. The member or key *$schema* that is the schema reference is not changed by the user. A file whose value is not valid against its schema is saved all the same.

## Catalogue

The interface shows the *catalogue* (*lip-catalog*(7)), and requests its files only while it runs. It ranks the mods, tells which versions fit the selected workspace, and offers variants as *lip-catalog*(7), "Popularity", "Compatibility of the server" and "Offered variants" define.

The user may ask the interface to open the page of a mod. *lip* opens it only when its URL is absolute and has the scheme *http* or *https*, in the browser of the user; otherwise, or when the system cannot open it, the interface says so.

## CurseForge

Besides the catalogue, the interface may list projects of CurseForge <https://www.curseforge.com/minecraft-bedrock> that the user can install as packages of *lip-package*(7), "CurseForge", naming each by the package argument *curseforge.com/<id>*, *<id>* its *id*. It lists the addons, maps, worlds, texture packs and scripts for Minecraft Bedrock that have a file whose name ends with *.mcaddon*, *.mcpack* or *.mcworld*, compared ASCII case-insensitively. A build of *lip* without an API key lists none, and sends CurseForge no request. *lip* sends these requests only while the interface runs, and writes nothing that it reads from them to a file.

# OPTIONS

No command-specific options beyond the common options of *lip*(1) (*--open*, *-h*, *--help*).

# EXIT STATUS

*lip* exits with code 0 when the user quits the interface, whatever the commands carried out in it did, and whatever code the servers exited with.

# ENVIRONMENT

See *lip*(1), ENVIRONMENT, and *LC_ALL*, *LC_MESSAGES*, *LANG* (*lip-tui*(1), "Language").

# FILES

- *workspaces.json* in the state directory: the workspace list ("Workspaces").
- *config.toml* in the config directory: the user configuration, which gives the interface language ("Language"), and which "GitHub reachability" may write (*config.toml*(5)).
- The cache directory (*lip-userspace*(7), "Cache"): the schemas of configuration files that are URLs ("Schemas"), and the files of the catalogue ("Catalogue").

# EXAMPLES

```
lip
lip --open levimc://install/github.com/LiteLDev/LeviOptimize
```

# SEE ALSO

*lip*(1), *lip-config*(1), *lip-daemon*(1), *lip-run*(1), *lip-setup*(1), *config.toml*(5), *lip.toml*(5), *lip-catalog*(7), *lip-workspace*(7), *lip-userspace*(7), *lip-uri*(7)

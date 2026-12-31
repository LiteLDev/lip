config.toml(5)

# NAME

config.toml - the configuration files

# SYNOPSIS

*config.toml*, in the config directory (*lip-userspace*(7)).

*.lip/config.toml*, in a workspace (*lip-workspace*(7)).

# DESCRIPTION

There are two *scopes* of configuration, each with its own file and its own configuration keys:

[[ *Scope*
:[ *File*
:[ *Schema*
|  user
:  *config.toml* in the config directory: the *user configuration*.
:  *config.schema.toml*
|  workspace
:  *.lip/config.toml* in a workspace: the *workspace configuration* of that workspace.
:  *workspace-config.schema.toml*

Each file is a TOML file, valid against the schema of its scope: *format* and a mapping of configuration keys of its scope to values. Keys that are not configuration keys of its scope are ignored. If the file is missing, unreadable or invalid, every key of its scope is absent, unless, for the user configuration, *lip-compatibility*(7), "liprc.json" reads a configuration instead.

The *value* of a configuration key is the value the file gives it; when the file does not give it one, it is its default, and a key without a default then has no value.

*lip config set* and *lip config delete* (*lip-config*(1)) write the file of the scope atomically, with *format* and without the keys at their default and the keys that have no value. Writing *.lip/config.toml* creates *.lip* when it is missing.

These files are those of *lip*. Another host stores the configuration in its own way, with the same keys, values and defaults (*lip-sdk*(3), "Configuration of the host").

## User configuration

[[ *Key*
:[ *Presence*
:[ *Value*
|  *format*
:  required
:  *4*.
|  *github\_proxy*
:  optional
:  A string: a URI, or empty.
|  *language*
:  optional
:  *"en"*, *"zh-Hans"* or *"zh-Hant"*.
|  *run\_hooks*
:  optional
:  A boolean.

The configuration keys of the user scope are *github\_proxy* and *language*, both without a default, and *run\_hooks*, default *true*.

*github\_proxy* says how *lip* sends *GitHub requests*: its HTTPS requests whose URL has the host *github.com*, or a host ending with *.github.com* or *.githubusercontent.com* (git repositories, downloads and the other requests to GitHub that this protocol names):

- A URI: a GitHub request for the URL U is sent to the URL that is the URI, followed by */* unless it ends with */*, followed by U; a request that fails through it is sent to U directly. Once a request through it failed to connect or timed out, the later requests of the same operation may be sent to U directly. A URI that ends with */github.com* or */https://github.com*, optionally followed by */*, is read without that ending.
- Empty: *lip* sends them directly.
- No value: *github\_proxy* is then *not configured*; with any value, it is configured. When the user is in mainland China ("Region"), *lip* sends them as for the URI *https://gh-proxy.org/https://github.com*, the *automatic proxy*; otherwise it sends them directly.

*Region*

The user is *in mainland China* when the time zone of the system, or a locale of the user, says so. Elsewhere than on Windows, the time zone of the system is the one that the environment variable *TZ* of the client names, when it is set and not empty, and otherwise the one the system is set to:

- The time zone is *Asia/Shanghai*, *Asia/Chongqing*, *Asia/Chungking*, *Asia/Harbin*, *Asia/Urumqi* or *PRC*, or, on Windows, *China Standard Time*; compared ASCII case-insensitively.
- A locale is, on Windows, the name of the display language and that of the format locale of the user, such as *zh-CN*; elsewhere, each value of the environment variables *LC\_ALL*, *LC\_MESSAGES* and *LANG* of the client (*lip-daemon*(1)) that is not empty, without what follows its first *.* or *@*. Its subtags are its parts between *-* and *\_*. A locale says so when one of its subtags after the first is *CN*, or when it is the single subtag *zh*; compared ASCII case-insensitively. So *zh\_CN.UTF-8* and *zh* say so, and *zh-Hans*, *zh\_TW* and *en\_US* do not.

LeviLauncher and LeviLauncher for Android decide the same way. The host reads the time zone of the system and the locales of the user, never an SDK: an SDK decides from those that the *Environment* of its host gives (*lip-sdk*(3), "Host interfaces"), by *config.isMainlandChina*.

*run\_hooks* says whether the workspace operations run the hook commands of packages: with *false*, none runs, as with *--no-hooks*; with *true*, those that the user lets run (*lip-workspace*(7), "Confirming hook commands").

*language* is the language of the interface (*lip-tui*(1), "Language"): English with *en*, Simplified Chinese with *zh-Hans*, and Traditional Chinese with *zh-Hant*.

## Workspace configuration

[[ *Key*
:[ *Presence*
:[ *Value*
|  *format*
:  required
:  *4*.
|  *restart*
:  optional
:  *"never"* or *"on-failure"*.

The only configuration key of the workspace scope is *restart*, default *never*: whether the server of the workspace is restarted when it exits with an exit code other than 0 (*lip-run*(1), "Restarting"): never with *never*, and with *on-failure* as lip-run(1) defines.

# FILES

- *config.toml* in the config directory: the user configuration.
- *.lip/config.toml* in a workspace: the workspace configuration (*lip-workspace*(7), "The .lip directory").

# SEE ALSO

*lip-config*(1), *lip-tui*(1), *lip-sdk*(3), *lip-userspace*(7), *lip-workspace*(7)

# lip-catalog(7)

## NAME

lip-catalog - the catalogue of mods of levimc.org, and what lip and the launchers derive from it

## DESCRIPTION

The **catalogue** is the set of JSON files below `https://levimc.org/api/v5/mods/`, version 5 of the API of levimc.org, the only version that the programs read. `lip` reads it in its interface ([lip-tui(1)]) and when it opens a link ([lip-uri(7)]); LeviLauncher and LeviLauncher for Android, the **launchers**, read it to list mods and to install them into their instances, the workspaces whose side is `"client"` ([lip-workspace(7), "Workspaces of the client"](lip-workspace.md#workspaces-of-the-client)). This page defines what these programs read from it, and what they derive from what they read. A program that reads the catalogue is a **client of the catalogue**.

The catalogue only tells what a mod is and where it fits: what a program installs is decided by the package that it installs ([lip-package(7)]), as a workspace operation decides it ([lip-workspace(7)]).

### Files

| File | Describes |
|---|---|
| `https://levimc.org/api/v5/mods/index.json` | Every mod of the catalogue, `index.json`. |
| `https://levimc.org/api/v5/mods/<id>/index.json` | The **file of the mod** whose member `id` in `index.json` is `<id>`, written as it is, `/` included. |

An id that `index.json` does not list may have a file of its own: `github.com/LiteLDev/LeviLamina`, which no mod of `index.json` is, has the file `https://levimc.org/api/v5/mods/github.com/LiteLDev/LeviLamina/index.json`, the **file of LeviLamina**, which "Compatibility of the server" and "Compatibility of the client" read.

A client of the catalogue reads a file of it with an HTTPS GET of its URL, following redirects, whatever `github_proxy` ([config.toml(5)]) is. A file of the catalogue that cannot be read, or that is not a JSON object, is not a failure of a command: what it would tell is not known.

`lip` keeps each file that it reads in the cache, as the `http-<H>` entry of its URL with its `http-<H>.meta` entry ([lip-userspace(7), "Cache"](lip-userspace.md#cache)), and writes nothing else that it reads from them to a file:

- When the `fetched` of the meta entry is less than 10 minutes ago, `lip` reads the file from the cache, and sends no request.
- Otherwise it sends the GET, with the header `If-None-Match` with the `etag`, and `If-Modified-Since` with the `last_modified`, that the meta entry records, when the `http-<H>` entry exists. A response of status 304 says that the file is unchanged: `lip` reads the entry, and writes the meta entry again with the time now. A response of status 2xx is the file: `lip` writes the entry and its meta entry.
- When the request fails, or its response has another status, `lip` reads the `http-<H>` entry when it exists, however old it is.

A launcher keeps the files it reads in a cache of its own, whose location and content are not defined here, by the same rules: a file read less than 10 minutes ago is read from the cache; an older one is asked for again with `If-None-Match` and `If-Modified-Since` from the response that gave it, a response of status 304 keeping it; and one that cannot be read again is read from the cache, however old it is.

Within one process, a file read less than 10 minutes ago may be used again without reading the cache.

### Members

A client of the catalogue reads the members below, and no other. A member that is missing, or that is not of the type stated, is read as the value that the table gives for it, or as missing when it gives none. Text that the programs only show to the user is shown as it is; how is not defined here.

`index.json` is an object whose member `mods` is an array of objects, one for each **mod**, in the order of **relevance**. A mod whose `id` is missing, or empty, or equal, ASCII case-insensitively, to the `id` of a mod before it, is left out. An `id` is read and compared as given, white space included: an `id` of white space is not empty, and `" a"` is not `"a"`.

| Member of a mod | Value |
|---|---|
| `id` | A string: a package argument ([lip(1), "Package arguments"](lip.md#package-arguments)) that names the mod, a remote repository source. A mod is found by its `id`, compared as package names are ([lip-package(7), "Terms"](lip-package.md#terms)), without the variant of a package identity. |
| `name` | A string; the last element of `id` when missing. Shown. |
| `description`, `owner`, `url`, `license` | Strings. Shown. |
| `tags` | An array of strings. Shown, and used to filter, as levimc.org does; not defined here. |
| `side` | An array of strings: the sides that the latest version of the mod has an entry for. |
| `platform` | An array of strings: the platforms that the latest version of the mod has an entry for. |
| `deps` | An object mapping the dependency keys of the latest version of the mod to their ranges. |
| `stars` | A non-negative integer; 0 when missing. |
| `downloads` | A non-negative integer; when missing, the mod has no download count ("Popularity"). |
| `updated`, `created` | Strings: [RFC 3339] date-times. |
| `requiredBy` | A number; 0 when missing. Shown. |
| `kinds` | An array of strings: what the latest version of the mod installs, `"modpack"` alone, or any of `"mod"`, `"addon"` and `"world"`. Other strings are left out; without any, `["mod"]`. A mod is a **modpack**, its latest version a modpack ([lip-package(7), "Resolution"](lip-package.md#resolution)), when its `kinds` has `"modpack"`. |
| `games` | The **games** of the latest version of the mod ("Games"). Shown, and used to filter, by `lip` with its member `server` and by a launcher with its member `client`; how is not defined here. |

A `stars` or a `downloads` whose value is negative, has a fraction or is not a number is read as if the member were missing. Whether a number is an integer depends on its value, not on how it is written: `3.0` and `1e2` are the integers 3 and 100, and `2.5` has a fraction.

The file of a mod is an object; besides the members of a mod above, which it may have too, a client of the catalogue reads:

| Member | Value |
|---|---|
| `id` | A string: the `id` of the mod; the `<id>` of its URL when missing. |
| `repository` | A string. Shown. |
| `versions` | An array of objects, one for each **version** of the mod, the newest first. A version whose `version` is missing or empty is left out. |
| `latest` | An object whose members `version` and `variant` are strings: the version, and the variant of it, that the catalogue offers ("Versions and variants"). |
| `dependencies` | An object mapping ids of packages, in lowercase, to objects whose members `id`, `name`, `owner` and `url` are strings: the dependencies of the mod as the catalogue names them. Shown. |
| `readmes` | An array of objects whose members `lang` (a [BCP 47] tag, such as `zh-Hans`) and `text` are strings: the READMEs of the mod. One without `text`, or with an empty one, is left out. |

A version:

| Member | Value |
|---|---|
| `version` | A string: the version of the package, a [SemVer] version. |
| `format` | A number: `4` for a version read from a package file ([lip.toml(5)]); missing for a version read from a `tooth.json` ([lip-compatibility(7), "tooth.json"](lip-compatibility.md#toothjson)). |
| `released` | A string: an [RFC 3339] date-time. Shown. |
| `variants` | An object that maps each variant of the version, `""` for the default variant, to an array of its **entries**: objects whose members `side` and `platform` are strings, and whose member `deps` maps dependency keys to ranges, as those of a package file do ([lip.toml(5)]). A version without `variants` has no entries: which variants it has is not known. |
| `games` | The games of the version ("Games"). |
| `builds` | An object whose member `client`, when it is an array, holds strings, the builds of the client of the game, such as `1.26.60.05`, that the version runs on as the catalogue derives them. Read only in the file of LeviLamina ("Compatibility of the client"); its other members are not read. |

A key of `deps`, of a mod or of an entry, is read as a key of `deps` of a package file is ([lip.toml(5)]): `<id>` or `<id>#<variant>`, where an `<id>` without `/` stands for `github.com/LiteLDev/` followed by it, so that `LeviLamina` and `LeviLamina#lua` name `github.com/LiteLDev/LeviLamina`. A key of `deps` that is a virtual dependency ([lip.toml(5)]) names no package: it says that the entry is that of a modpack, and is not a dependency.

#### Games

The `games` of a mod or of a version is an object whose members `server` and `client`, when they are arrays, hold the versions of the game, each a string `a.b.c`, that the mod or the version runs on as a server and as a client, as the catalogue derives them along all of its dependencies, on the game, on the loader and on other packages, directly or through other packages. A game version is **one of** them when its **release** is: for a version of the server, `a.b.c` of `a.b.c` and of `a.b.c-patch.d`; for the game of an instance, as "Compatibility of the client" defines. When `games` has no such member, the catalogue does not say, which is not the same as an empty array.

### Popularity

Every client of the catalogue ranks the mods of `index.json` by how popular they are, among all of them, before any search or filter. Of the N mods of `index.json` ("Members"; those left out are not counted), in their order, mod i has its `stars` s<sub>i</sub> and its downloads d<sub>i</sub>, its `downloads`, or 0 when it has no download count. S is the array of all s, and D the array of all d, each sorted from the highest.

- k<sub>i</sub>, the **mods above** mod i, is the larger of how many s are greater than s<sub>i</sub> and how many d are greater than d<sub>i</sub>.
- The **percentile** of mod i is k<sub>i</sub> / N: 0 for a mod that no mod is above, and below 1.
- The **heat** of mod i is round(sqrt((S[k<sub>i</sub>] + 1) × (D[k<sub>i</sub>] + 1))) − 1, an integer, S and D indexed from 0, rounding halfway values away from zero, computed in IEEE 754 double precision.

So the heat never rises with k, and is never above the heat of the stars and downloads of the mod itself. Ordering the mods by popularity orders them by ascending percentile. [`conformance/catalog/heat.json`](../conformance/catalog/heat.json) holds mods with the k, the percentile and the heat that each must have, and [`conformance/catalog/heat-edge.json`](../conformance/catalog/heat-edge.json) lists of mods, as `index.json` has them, with the mods that are left in and what each must have.

### Versions and variants

A version is a **prerelease** when its `version` contains `-`, whatever else the file says, build metadata included. The **latest version** of a mod is the first of its versions that is not a prerelease, or the first when every one is.

#### Legacy client variants

A version read from a `tooth.json` keeps the build of a mod for the client in the variant `client`, or in `client_<y>` beside the variant `<y>`, `<y>` one or more characters; a version read from a package file keeps it in an entry of the side `"client"` of `""`, or of `<y>`. In this section, an entry is **of the side `"client"`** when its `side` is `"client"`, compared exactly.

The catalogue **folds** the versions read from a `tooth.json`, so that both show the same variants: in a version whose `format` is not the number 4, a variant L that is `client` or `client_<y>`, and that has an entry of the side `"client"`, is not in `variants`; its entries of the side `"client"` are among those of its **base**, `""` for `client` and `<y>` for `client_<y>`, and its other entries are left out of the file. So a variant `client` or `client_<y>` of such a version has no entry of the side `"client"`, while a version of format 4 has its variant `client` as its package file has it. The variant of `latest` names the base of a variant so folded. A client of the catalogue reads `variants` and `latest` as the file has them, and folds nothing itself. The files below [`conformance/catalog/mods/`](../conformance/catalog/mods/) are files of the catalogue that hold versions of both kinds.

When a launcher installs a variant V of a version that is not of format 4, read from a `tooth.json`, it asks for the variant `client`, when V is `""`, or `client_<V>` otherwise, which the package of that version has for the client ([lip-compatibility(7), "tooth.json"](lip-compatibility.md#toothjson)), unless the `variants` of that version has a variant of that name, or V is itself such a variant; when the release has no such variant, it asks for V. [`conformance/catalog/installvariant.json`](../conformance/catalog/installvariant.json) holds variants of versions with the variant that a launcher asks for. `lip` installs no such variant: the variants of the server of such a version are those of its `tooth.json` other than `client` and `client_<y>`.

#### Offered variants

The **offered variants** of a version are, in this order:

- for `lip`, the variants that have an entry of the side `"server"`, other than a variant `client` or `client_<y>` of a version whose `format` is not the number 4, which "tooth.json" ([lip-compatibility(7)](lip-compatibility.md#toothjson)) reads for the client only: `""`, then the others in the order the file first names them. The offered variants of a mod are those of its versions, in the same order. `lip` offers first the variant of `latest` when the latest version offers it, and otherwise the first that the latest version offers.
- for a launcher, the variants that have a client entry ("Compatibility of the client"): `client`, then `""`, then the others in ordinal order of their names. A launcher offers first the first of them.

A version without `variants` offers the variant `""` alone. [`conformance/catalog/offered.json`](../conformance/catalog/offered.json) holds the versions of the files of `conformance/catalog/mods/` with the variants that each offers, and the variant that `lip` offers first.

### Compatibility of the server

The **game** of a workspace of the server is the version of the installed package of `github.com/LiteLDev/bds` ([lip-package(7), "The server"](lip-package.md#the-server)), and its **loader** that of the installed package of `github.com/LiteLDev/LeviLamina`; package ids are compared ASCII case-insensitively. A variant v of a version **fits** a workspace of the server when all of these hold:

1. The version offers v to `lip` ("Offered variants").
2. When the version has `games` with `server`, the game is one of them; a workspace without a game fits no such version.
3. When the version has entries, one of its entries of v of the side `"server"`, for the platform `"win-x64"` or without `platform`, has, for each of its dependencies:
   - on `github.com/LiteLDev/LeviLamina`, with any variant: a range that contains the loader; a workspace without a loader fits no such entry;
   - on `github.com/LiteLDev/bds`, with any variant, when the version has no `games` with `server`: a range that contains the game; a workspace without a game fits no such entry.

A range that is not a range ([lip-package(7), "Terms"](lip-package.md#terms)), or a game or a loader that is not a version, rules nothing out. So a variant that depends on neither fits every workspace whose game its `games` names. The versions of a mod that fit a workspace are listed in the order of its file, the newest first.

A version of LeviLamina, as the file of LeviLamina ("Files") lists it, is **for** the versions of the game that the range of a dependency on `github.com/LiteLDev/bds` of one of its entries of the side `"server"` for the platform `"win-x64"`, or without `platform`, contains. The **versions of LeviLamina for** a version of the game are those of the file of LeviLamina that are for it, those that are not prereleases first, each in the order of the file. The **loader for** a version of the game is the first of them; when there is none, or the file of LeviLamina cannot be read, there is none. `lip` reads the file of LeviLamina to list and to choose the versions of LeviLamina for a game ([lip-setup(1), "The loader"](lip-setup.md#the-loader), [lip-tui(1), "Server setup"](lip-tui.md#server-setup)); it still obtains the package of the version it chooses from its source ([lip-package(7), "Remote repositories"](lip-package.md#remote-repositories)).

### Compatibility of the client

A launcher installs into an instance only entries whose `side` is `"client"`, compared exactly, and whose `platform` is the platform of the instance ([lip-workspace(7), "Workspaces of the client"](lip-workspace.md#workspaces-of-the-client)), compared ASCII case-insensitively. Of a variant v of a version, these are its **client entries**; a version without them is not offered in v.

The **game of an instance** is the version of the client of Minecraft that it runs, as the launcher names it: three or four decimal numbers separated by `.`, optionally after a `v` or `V`, such as `1.21.50.07`. Its **release** is `a.b.c` and its **patch** `a.b.c-patch.d`, the numbers written without leading zeros, for a game `a.b.c.d`; a game of three numbers `a.b.c` has the release `a.b.c` and no patch. When c is 1000 or more, of a game of three numbers or of four, they are `a.b.c'` and `a.b.c'-patch.d'` instead, c' being c / 100 rounded down and d' the rest of that division, whatever the fourth number is: `1.21.13001.0` and `1.21.13001` have the release `1.21.130` and the patch `1.21.130-patch.1`. A game version **satisfies** a range of a dependency on the client game, `github.com/LiteLDev/minecraft` ([lip-package(7), "The client game"](lip-package.md#the-client-game)), when its release does, or when the range contains `-patch` and its patch does; its patch is compared with no other range. A string that is not a game satisfies no range. Two games are **equal** when they have as many numbers and each number of one equals that of the other as a number, so that `1.21.132.1` equals `1.21.132.01`, and does not equal `1.21.132`. [`conformance/catalog/clientgame.json`](../conformance/catalog/clientgame.json) holds games and ranges with whether each game satisfies each range.

The **loader list** is read from the file of LeviLamina ("Files"), which a launcher reads and keeps as it does every file of the catalogue; it **can be read** when that file can. For each version V of that file, in its order, each string of the `client` of its `builds` ("Members") that is a game of an instance is a game for which the loader list has the `version` of V; strings that are not games are left out, and so is a version that the loader list already has for that string. A game of an instance has the versions that the loader list has for the games equal to it, each version once, in the order of the file. [`conformance/catalog/loaderlist.json`](../conformance/catalog/loaderlist.json) holds the loader list of [`conformance/catalog/mods/github.com/LiteLDev/LeviLamina/index.json`](../conformance/catalog/mods/github.com/LiteLDev/LeviLamina/index.json), and games with the versions that each has.

Of a variant v of a version, its **loader ranges** are the ranges of the dependencies of its client entries on `github.com/LiteLDev/LeviLamina`, with any variant; its **game ranges** those of its dependencies on `github.com/LiteLDev/minecraft`, with any variant; and its **games** the `client` of its `games`. When it has none of these three and has other dependencies, it has the loader ranges and the game ranges **inherited** along them: breadth first, from each dependency in ordinal order of its key, a package found by its id in the catalogue, at most once, and at most 8 dependencies deep, gives the loader ranges and the game ranges of the newest version of its offered variant ("Offered variants") whose version satisfies the range of the dependency; when it gives none, its own other dependencies are searched the same way. So a mod that depends on a mod that depends on LeviLamina fits where that mod fits.

A variant of a version **runs on** a game G when:

1. When it has games: the release of G is one of them, and, when it has loader ranges and the loader list could be read, G has a version of LeviLamina that a loader range contains.
2. Otherwise: when it has game ranges, G satisfies one of them; and, when it has loader ranges, the loader list could be read and G has a version of LeviLamina that a loader range contains.

### Installing from the catalogue

When the user asks a launcher to install a variant v of a mod of the catalogue into an instance, optionally naming a version, and the version of LeviLamina to install with it, the launcher decides as follows, before it carries out any workspace operation. The versions of v are taken from the newest, by [SemVer] precedence.

1. **The version.** A version that the user names is the version of v whose `version`, without a leading `v`, equals it ASCII case-insensitively; when there is none, the launcher installs nothing, and says that the version is not found. Without one, it is the newest version that is not a prerelease and runs on the game of the instance; otherwise the newest that runs on it; otherwise the newest. A variant without versions installs nothing.
2. **The loader.** The version **needs the loader** when it has loader ranges. When LeviLamina is installed in the instance, at a version that a loader range contains, nothing is done for it. Otherwise the **loader choices** are the versions of LeviLamina that the loader list has for the game of the instance and that a loader range contains, the newest first; the loader installed is the one that the user names, when it is among them, and otherwise the first of them that is not a prerelease, or the first when every one is. It replaces the installed LeviLamina, which may be a downgrade, and the launcher says so.
3. **What it does.** The operation **installs** the package when it is not installed; when it is, it **upgrades** or **downgrades** it to a newer or an older version, **marks** it explicitly installed when it is installed at that version as a dependency package, and otherwise **reinstalls** it.
4. **When it refuses.** The launcher refuses to install, saying why, by the first of these that applies: the version needs the loader and the loader list cannot be read; the version needs the loader, has game ranges or has games, and does not run on the game of the instance; the version needs the loader and the launcher cannot tell whether LeviLamina is installed; LeviLamina must be installed and there is no loader choice; or the user named a loader that is not among the loader choices.

Otherwise it installs the loader, as step 2 decides, then the package argument `<id>#<v>@<version>`, `#<v>` left out for the default variant, the variant asked for as "Legacy client variants" defines, each by a workspace operation of the instance. The operation decides what it installs; when it fails, nothing of it is installed ([lip-workspace(7), "Atomicity"](lip-workspace.md#atomicity)).

The version that an update of a package installs is the one that step 1 picks, without a version named, for the offered variant that a launcher offers first, when it runs on the game of the instance, and none otherwise; when the game of the instance is not known, or the loader list cannot be read, it is the latest version.

### Setting up an instance

A launcher sets up a new instance for a version of a package whose client entry is that of a modpack ([lip-pkg(1), "Importing a modpack"](lip-pkg.md#importing-a-modpack)) as `lip` sets up the server of a pack ([lip-install(1), "Setting up"](lip-install.md#setting-up)), with the loader list for the builds list:

- When the version has loader ranges, the game and the loader are those of the first pair (L, G) found by searching the versions L of LeviLamina of the loader list that a loader range contains, those that are not prereleases first, each from the newest, and, for each L, the games G of the loader list that have L, from the newest, that satisfy every game range, and that the launcher can set up; games are compared number by number. When there is none, the launcher sets up nothing.
- Otherwise, when it has game ranges, the game is the newest of the games that the launcher can set up that satisfies them, and no loader is set up. When there is none, the launcher sets up nothing.

The versions of the game that a launcher can set up for an instance are, here, those of the versions of the client of the platform of the instance ("Versions of the client") that are not previews; how it sets one up is not defined here.

### Versions of the client

The **versions of the client** of a platform, the versions of the client of Minecraft that the launchers can set up on it, are read from one of these files of levimc.org, which a launcher reads and keeps as it does the files of the catalogue ("Files"), platforms compared ASCII case-insensitively:

| Platform | File | Versions |
|---|---|---|
| `win-x64` | `https://levimc.org/api/v5/mc/gdk/versions/index.json` | An object whose members `release` and `preview`, when they are arrays, hold objects whose member `version` is a string: a version of the client, a **preview** when it is in `preview`. `release` is read before `preview`. |
| `android-arm64`, `android-arm`, `android-x64`, `android-x86` | `https://levimc.org/api/v5/mc/android/versions/index.json` | An object whose member `arm64-v8a`, `armeabi-v7a`, `x86_64` or `x86`, for these platforms in this order, when it is an array, holds objects whose member `version` is a string: a version of the client, a preview when the member `beta` of the object is `true`. |

A platform not in this table has no versions of the client. Each version of the client is read in the order of the file; one that is not a game of an instance ("Compatibility of the client"), or that is equal to one before it, is left out. Other members of the files, such as what a launcher installs a version from, are not defined here; a file that cannot be read, or that is not a JSON object, has no versions. The packages of the client game ([lip-package(7), "The client game"](lip-package.md#the-client-game)) that a launcher defines are those of these versions. [`conformance/mc/clientversions.json`](../conformance/mc/clientversions.json) holds the versions of the client of [`conformance/mc/gdk-versions.json`](../conformance/mc/gdk-versions.json) and [`conformance/mc/android-versions.json`](../conformance/mc/android-versions.json), and of other files.

## FILES

- `http-<H>` and `http-<H>.meta` entries in the cache directory of `lip`: the files of the catalogue ([lip-userspace(7), "Cache"](lip-userspace.md#cache)).

## SEE ALSO

[lip-tui(1)], [lip-pkg(1)](lip-pkg.md), [lip.toml(5)], [config.toml(5)], [lip-package(7)], [lip-workspace(7)], [lip-userspace(7)](lip-userspace.md), [lip-uri(7)], [lip-compatibility(7)](lip-compatibility.md)

[lip-tui(1)]: lip-tui.md
[lip-uri(7)]: lip-uri.md
[lip.toml(5)]: lip.toml.md
[config.toml(5)]: config.toml.md
[lip-package(7)]: lip-package.md
[lip-workspace(7)]: lip-workspace.md
[RFC 3339]: https://www.rfc-editor.org/info/rfc3339
[BCP 47]: https://www.rfc-editor.org/info/bcp47
[SemVer]: https://semver.org/spec/v2.0.0.html

# lip-package(7)

## NAME

lip-package - archives, packages, sources and resolution

## DESCRIPTION

### Terms

- **ASCII case-insensitive**: Two strings are equal ASCII case-insensitively when equal after `A`–`Z` is replaced by `a`–`z` in both.
- **archive**: A tree of regular files and directories, each named by its path from the root; one of:
  - **ZIP archive**: a file in the ZIP format ([APPNOTE]), by content, whatever its name. Each entry must be a regular file or directory; entry paths are decoded as UTF-8, must be `/`-separated, and must not be empty, start with `/`, or contain a `..` segment or `\`.
  - **directory archive**: a directory, taken as the archive of its contents. The name of each file and directory below it must not contain `\`.
  - **git archive**: the tree of a git commit ([Git objects]), with only its regular files (modes `100644` and `100755`) and trees. The name of each entry of each of its trees must not be empty, `.` or `..`, or contain `/` or `\`.
- **package file**: The TOML file `lip.toml` at the root of an archive, read with its templates rendered ([lip.toml(5)]).
- **package**: An archive whose package file is valid ([lip.toml(5)]), or one that [lip-compatibility(7), "tooth.json"](lip-compatibility.md#toothjson) reads as such, or one that "The server" or "CurseForge" defines.
- **package id**: The `id` of a package, a [Go module path], compared ASCII case-insensitively.
- **version**: A [SemVer] version, without a leading `v`.
- **version of a package**: The `version` of its package file.
- **range**: A string that [`SemVersionRange.Parse`] of Semver for .NET 3.0.0 accepts with its default options, with the matching semantics of that range. A version satisfies a range that matches it.
- **variant**: `""`, or a string matching `^[a-z0-9_]+(/[a-z0-9_]+)?$`.
- **side**: `"server"` or `"client"`.
- **platform**: A .NET runtime identifier ([RID]).
- **environment**: A pair (side, platform) for which packages are resolved.

### Sources

A **source** is a string naming packages, in one of four forms:

| Form | Syntax | Names |
|---|---|---|
| Remote repository | `<repo>[#<variant>][@<ref>]` | A git repository; a git archive per selected commit |
| URL | `<url>[#<variant>]` | A ZIP archive downloaded over HTTPS |
| Local file | `<local-path>[#<variant>]` | A ZIP archive, or the archive of a package file, on the local file system |
| Local directory | `<local-path>[#<variant>]` | A directory archive on the local file system |

| Placeholder | Value |
|---|---|
| `<repo>` | A Go module path; see "Remote repositories". |
| `<url>` | `https://` followed by the rest of an absolute URI ([RFC 3986]). |
| `<local-path>` | A path on the local file system; its syntax is not defined here. |
| `<variant>` | A variant other than `""`. |
| `<ref>` | `<version>`, `branch:<name>`, `tag:<name>` or `rev:<commit>`. |
| `<version>` | A version. |
| `<name>` | A git ref name; see "Remote repositories". |
| `<commit>` | 40 hexadecimal digits. |

The **location** of a source is the part before its `#` (and before its `@`, for a remote repository). By the first match: a location starting with `https://` is a URL; one that is a local path is a local file or local directory, by what it names; any other is a remote repository.

The **variant of the source** is the part after the `#`, or `""` without `#`; a `#` followed by nothing is invalid. A remote repository is split first at its first `@`, then the part before it at its first `#`. A URL is split at its first `#`; a local path at its last `#`.

A source with any other URI scheme is invalid.

### Remote repositories

A **remote repository** names the git repository at `https://<repo>.git`. `<repo>` must be a valid [Go module path], and is compared ASCII case-insensitively.

A **version tag** is a tag named `v` followed by a version.

The **ref** after `@` selects commits:

| Ref | Selects |
|---|---|
| none | The commit of every version tag |
| `<version>` | The commit of the tag `v<version>` |
| `branch:<name>` | The commit `refs/heads/<name>` points to |
| `tag:<name>` | The commit `refs/tags/<name>` points to |
| `rev:<commit>` | The commit with that id, compared case-insensitively |

An annotated tag is peeled to its commit. `<name>` must be a valid ref name ([git-check-ref-format]). Any other ref is invalid.

A commit selected through the tag `vV` (with no ref, the ref `V`, or the ref `tag:vV`) has the **tag version** V; any other selected commit has none.

The git archive of each selected commit must be a package whose package id equals `<repo>`. When it has a tag version, the version of the package must equal it.

### The server

The source `github.com/LiteLDev/bds`, compared ASCII case-insensitively, names the Bedrock Dedicated Server of Minecraft. It names no git repository: `lip` defines its packages itself, from the builds list, and they are in no archive.

The **builds list** is the response body of an HTTPS GET of `https://levimc.org/api/v4/mc/versions/`, following redirects: a [JSON] object. Its members `server/win-x64` and `server/linux-x64`, when they are arrays, hold the builds of those platforms. A **build** is a string that is four decimal numbers separated by `.`. A build a.b.c.d is a build of two versions, written here without the leading zeros of its numbers: a.b.c, and a.b.c-patch.d, which no other build of the platform is a build of. Anything else in the builds list is ignored. A builds list that cannot be obtained, or is not a JSON object, names no package.

For each version V that a build is a build of, the source names one package, without a tag version and without a commit. Its package file has `format` 4, the `id` `github.com/LiteLDev/bds`, the `version` V, an `info` that is not defined here, and these variants, each only when its platform of builds has a build of V, B being the first such build in the array of that platform:

| Variant | Platform of builds | Server |
|---|---|---|
| `""` | `win-x64` | The Windows server. |
| `"windows"` | `win-x64` | The Windows server. |
| `"linux"` | `linux-x64` | The Linux server. |

Each of these variants has one entry:

| Key | Entry of the Windows server | Entry of the Linux server |
|---|---|---|
| `side` | `"server"` | `"server"` |
| `platform` | `"win-x64"` | `"win-x64"` |
| `assets` | One asset, with `type` `"zip"`, `urls` `["https://www.minecraft.net/bedrockdedicatedserver/bin-win/bedrock-server-B.zip"]` and `place` `[{ src = "", dest = "" }]`. | The same, with `bin-linux` for `bin-win`. |
| `preserve` | `["server.properties", "allowlist.json", "permissions.json"]` | The same. |
| `purge` | `["bedrock_server.exe.bak", "packet-statistics.txt", "valid_known_packs.json", "behavior_packs/", "config/", "definitions/", "development_behavior_packs/", "development_resource_packs/", "development_skin_packs/", "resource_packs/", "world_templates/"]` | The same, without `"bedrock_server.exe.bak"`. |
| `hooks` | None. | None. |

The entry of the Linux server has the platform `"win-x64"`, the platform of every environment ([lip(1), "Environment"](lip.md#environment)), although the server it places runs on Linux.

When `lip` does not run on Windows, the file `bedrock_server` at the workspace root that installing a package of the variant `"linux"` writes has the mode 0755 ([chmod(2)]) once it is written. On Windows its mode is not defined here.

A workspace holds at most one package of this source, whatever its variant ([lip-workspace(7), "Valid states"](lip-workspace.md#valid-states), rule 3).

Without a ref, the source names these packages from the highest version to the lowest; with the ref `<version>`, the package of that version; with any other ref, none. Where a page names the archive of such a package, it is an archive without files.

### The client game

The source `github.com/LiteLDev/minecraft`, compared ASCII case-insensitively, names the client of Minecraft: the game that a launcher, such as LeviLauncher, sets up and runs in an instance. It names no git repository and no archive, and `lip` names no package of it: Resolve of it is empty. A launcher defines its packages: one for each version of the game that it can set up, written as the versions of the server are, whose only entry has the `side` `"client"`; and it satisfies a dependency on this source with the game of the instance, whose version must satisfy the range of the dependency, instead of installing an archive.

### CurseForge

A source whose location is `curseforge.com/<project>`, compared ASCII case-insensitively, `<project>` a decimal number without leading zeros, names the files of the project `<project>` of [CurseForge]. It names no git repository: `lip` defines its packages itself, from the CurseForge API, and they are in no archive.

`lip` reads the API with HTTPS GET requests that have the header `x-api-key`, whose value is not defined here, following redirects. The **project** is the member `data` of the [JSON] response to `https://api.curseforge.com/v1/mods/<project>`. Its **files** are the members of the arrays `data` of the responses to `https://api.curseforge.com/v1/mods/<project>/files?index=<index>&pageSize=50`, `<index>` being 0, 50, 100 and so on, until a response has fewer than 50 of them. When a response cannot be obtained or is not of this form, or the `gameId` of the project is not 78022 (Minecraft Bedrock), the source names no package.

A file F is **installable** when its `isAvailable` is `true`, its `downloadUrl` is a string starting with `https://`, and its `fileName` ends with `.mcaddon`, `.mcpack` or `.mcworld`, compared ASCII case-insensitively. The source names one package for each installable file, without a tag version and without a commit. Its version is `<id>.0.0` when the `releaseType` of F is 1 (release), `<id>.0.0-beta` when it is 2 (beta), and `<id>.0.0-alpha` otherwise, `<id>` being the `id` of F. Its package file has `format` 4, the `id` `curseforge.com/<project>`, that version, an `info` that is not defined here, and one variant, `""`, with one entry:

| Key | Value |
|---|---|
| `side` | `"server"` |
| `platform` | `"win-x64"` |
| `deps` | For each member of the `dependencies` of each file of the release of F whose `relationType` is 3 (a required dependency), the key `curseforge.com/<modId>`, `<modId>` the `modId` of that member, with the value `"*"`; and, when F has a game line, the key `github.com/LiteLDev/bds` with the game range of F. |
| `assets` | For each file G of the release of F, ordered by `id`, one asset, whose `type` is the extension of the `fileName` of G without its `.` and in lowercase (`"mcaddon"`, `"mcpack"` or `"mcworld"`), and whose `urls` is `[<downloadUrl>]`, `<downloadUrl>` the `downloadUrl` of G. |

Many projects publish the behavior pack and the resource pack of one release as two files. Two installable files F and G are **released together** when all of these hold:

- the `fileName` of each ends with `.mcpack`, compared ASCII case-insensitively;
- they have the same `releaseType`, and their `gameVersions` have the same set of strings;
- each has a `fileDate` that is an [RFC 3339] date-time, and these are at most 30 minutes apart;
- their **base names** are equal and not empty. The base name of a file is its `fileName` without `.mcpack`, in ASCII lowercase, split into words at every character that is not an ASCII letter or digit, without the words `b`, `r`, `bp`, `rp`, `beh`, `res`, `behavior`, `behaviour`, `behaviors`, `resource`, `resources` and `pack` and without the words that match `v?[0-9]+`, the remaining words joined with one space.

The **release** of F is F and every installable file that is connected to F through a chain of files released together. For example, `Frontline_BP_v1.2.mcpack` and `Frontline_RP_v1.2.mcpack` uploaded together are one release, so installing either version installs both packs; `Furniture Lite.mcpack` and `Furniture Full.mcpack` are not.

The **game lines** of F are read from the strings of its `gameVersions`. A string that is two or three decimal numbers separated by `.`, each read without its leading zeros, names a game version: `1.B.C` for `1.B` and `1.B.C`, and `1.A.B` for `A.B` and `A.B.C` when A is not 1 (CurseForge names the game `1.26.60` as `26.60`). Every other string is ignored. The game line of a game version `1.X.P` is `>=1.X.L <1.X.M`, L being P rounded down to a multiple of 10 and M being L + 10: the version and its hotfixes, such as `1.26.60` to `1.26.69` for `26.60` and `26.62`. The **game range** of F is its distinct game lines, from the highest to the lowest, joined with ` || `; for example `>=1.26.60 <1.26.70 || >=1.21.130 <1.21.140`.

Without a ref, the source names these packages from the highest version to the lowest; with the ref `<version>`, the package of that version; with any other ref, none. Where a page names the archive of such a package, it is an archive without files.

### URLs

A **URL** names the ZIP archive in the response body of an HTTPS GET of the location, following redirects; the location must be an absolute URI ([RFC 3986]) with a non-empty host.

### Local paths

A **local file** is a local path naming a file. When the name of the file ends with `.toml`, compared ASCII case-insensitively, the local file is a **local package file**: it names the archive whose only file is `lip.toml`, holding the bytes of the file. When the name of the file ends with `.mcpack`, `.mcaddon` or `.mcworld`, compared ASCII case-insensitively, the local file is a **local content file**, such as one that the user opens ([lip-uri(7), "Opening a file"](lip-uri.md#opening-a-file)): it names the archive of two files, the file itself at the path `<file name>`, its name with each `\` replaced by `_`, and `lip.toml`, a package file that `lip` defines, with:

| Key | Value |
|---|---|
| `format` | `4` |
| `id` | `content.local/<n>`, `<n>` the name of the file without its extension, in lowercase, with each run of characters other than `a`–`z` and `0`–`9` replaced by `-` and without leading and trailing `-`; `content` when that is empty. |
| `version` | `0.0.0` |
| `variants` | `""` with one entry: `side` `"server"`, `platform` `"win-x64"`, and `assets` with one asset, whose `type` is the extension of the name of the file without its `.`, in lowercase, and whose `src` is `<file name>`. |

Any other local file must be a ZIP archive. When the name of the file ends with `.mcmodpack`, compared ASCII case-insensitively, the local file is a **modpack file**: it names only modpacks ("Resolution"). A **local directory** is a local path naming a directory, which is a directory archive.

### Resolution

Resolve(source, range, environment) is the ordered sequence of **candidates** that `source` names for `environment`. A candidate is a package together with one of its entries, the **selected entry**. An omitted `range` matches every version.

1. Archives. The archives that `source` names, in this order:
   - a remote repository without a ref: the commit of each version tag whose version satisfies `range`, from highest to lowest [SemVer] precedence, and at equal precedence the lexicographically greater tag name first;
   - any other source: its single archive.

   An archive that cannot be obtained, or is not a package, contributes no candidate.

2. Entries. A package is a candidate, with the entry of `variants[v]` (v the variant of the source) whose `side` and `platform` equal the corresponding components of `environment`, when such an entry exists and the version of the package satisfies `range`. Otherwise it contributes no candidate. Of a modpack file ("Local paths"), a package whose entry is not that of a modpack with a game dependency contributes no candidate either.

The **identity** of a candidate is its package id, followed by `#` and the variant of the source when that is not `""`.

A member (key k, range R) of the `deps` of the selected entry, k not a virtual dependency ([lip.toml(5)]), is a **dependency**; it names the candidates of Resolve(k, R, environment).

A candidate is a **modpack** when the `deps` of its selected entry has the virtual dependency `@modpack`.

The **game dependency** of a modpack is the dependency in the `deps` of its selected entry whose key has the location `github.com/LiteLDev/bds` ("The server") when the `side` of that entry is `"server"`, and `github.com/LiteLDev/minecraft`, without a variant ("The client game"), when it is `"client"`; locations are compared ASCII case-insensitively. A modpack is set up from its game dependency ([lip-install(1), "Setting up"](lip-install.md#setting-up)); a launcher sets up the game of a modpack whose entry has the side `"client"` as that section sets up the server of a pack, with the client game for the server and the versions of the game that the launcher can set up for the builds list.

A candidate is a **mod** when its selected entry has an asset of type `"mcmod"`. The archive of that asset must have at its root a `manifest.json` that is a [JSON] object whose `name` matches `^[A-Za-z0-9][A-Za-z0-9._-]*$`: the **mod name**, compared ASCII case-insensitively.

## SEE ALSO

[lip.toml(5)], [lip-workspace(7)](lip-workspace.md), [lip-compatibility(7)](lip-compatibility.md)

[lip.toml(5)]: lip.toml.md
[APPNOTE]: https://pkware.cachefly.net/webdocs/casestudies/APPNOTE.TXT
[Git objects]: https://git-scm.com/book/en/v2/Git-Internals-Git-Objects
[git-check-ref-format]: https://git-scm.com/docs/git-check-ref-format
[Go module path]: https://pkg.go.dev/golang.org/x/mod/module#CheckPath
[chmod(2)]: https://man7.org/linux/man-pages/man2/chmod.2.html
[SemVer]: https://semver.org/spec/v2.0.0.html
[`SemVersionRange.Parse`]: https://github.com/WalkerCodeRanger/semver/tree/v3.0.0
[RID]: https://learn.microsoft.com/dotnet/core/rid-catalog
[RFC 3339]: https://www.rfc-editor.org/info/rfc3339
[RFC 3986]: https://www.rfc-editor.org/info/rfc3986
[JSON]: https://www.rfc-editor.org/info/rfc8259
[CurseForge]: https://www.curseforge.com/minecraft-bedrock

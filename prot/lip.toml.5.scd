lip.toml(5)

# NAME

lip.toml - the package file

# SYNOPSIS

*lip.toml*, at the root of an archive (*lip-package*(7)).

# DESCRIPTION

*lip.toml* is a TOML file. The package file is that file read with its templates rendered.

A package file is valid when it is valid against *lip.schema.toml*, which states the structure of "Keys" for programs, and satisfies everything this page says of it.

## Templates

Each string of the TOML file *lip.toml*, other than a key, is a *template*: text in the Scriban language (Scriban <https://github.com/scriban/scriban/blob/7.5.0/site/docs/language.md> 7.5.0). The package file is the value of that TOML file with each template replaced by its rendering, in which each member of the top-level object of the value as written is a variable of the same name, holding that member's value as written; e.g. *{{version}}* renders as the *version* written. A template that cannot be parsed or rendered makes the archive not a package. Everything else that this protocol says of the package file, its schema included, applies to the rendered value.

## Keys

Keys not described here are ignored.

The top-level table:

[[ *Key*
:[ *Presence*
:[ *Value*
|  *format*
:  required
:  *4*.
|  *id*
:  required
:  A string: the package id (*lip-package*(7), "Package ids").
|  *version*
:  required
:  A string: a version.
|  *info*
:  optional
:  A table of information for people; not used by *lip*.
|  *info.name*
:  optional
:  A string.
|  *info.description*
:  optional
:  A string.
|  *info.tags*
:  optional
:  An array of strings.
|  *info.logo*
:  optional
:  A string starting with *https://*: a URL whose response, directly or after 3xx redirects, is the logo image.
|  *variants*
:  required
:  A table that maps each variant, *""* for the default variant, to its entries: an array of one or more tables.

An entry:

[[ *Key*
:[ *Presence*
:[ *Value*
|  *side*
:  required
:  A string: a side.
|  *platform*
:  required
:  A string: a platform.
|  *deps*
:  optional
:  A table of strings: each key a dependency of one of the kinds of *lip-package*(7), "Dependency kinds", fake, ignored, short, virtual or normal, with its value. A normal key is *<id>* or *<id>#<variant>*, *<id>* a package id and the variant other than *""*, and its value is a range. A short key is a name without */*, which stands for *github.com/LiteLDev/* followed by it, as in a package argument (*lip*(1), "Package arguments"): *minecraft*, *bds* and *LeviLamina* are *github.com/LiteLDev/minecraft*, *github.com/LiteLDev/bds* and *github.com/LiteLDev/LeviLamina*.
|  *assets*
:  optional
:  An array of assets. At most one has the *type* *"mcmod"*, unless the entry is that of a modpack, which may have any number of them; any number have the *type* *"mcpack"*, *"mcaddon"* or *"mcworld"*.
|  *preserve*
:  optional
:  An array of globs.
|  *purge*
:  optional
:  An array of globs.
|  *hooks*
:  optional
:  A table with the optional keys *pre\_install*, *post\_install*, *pre\_uninstall* and *post\_uninstall*, each an array of strings.

A key of *deps* that starts with *@* names no package: *@modpack* and *@library* are *fake dependencies*, and every other one an *ignored key*. *@modpack*, whose value is *"\*"*, makes the entry that of a modpack (*lip-package*(7), "Resolution"); *@library*, whose value is *"\*"*, marks the package as a library, and changes nothing else. *@modpack* or *@library* with any other value is not valid; any other key that starts with *@* is ignored, whatever its value. These keys are case-sensitive: *@Modpack* is an ignored key. A key that does not start with *@* and ends in its first *#*, an empty variant, is not valid.

A key whose location is *github.com/LiteLDev/minecraft* or *github.com/LiteLDev/bds* is a *virtual dependency*, on the game of the workspace, not on a package (*lip-package*(7), "The game"). *github.com/LiteLDev/minecraft* is the canonical name, and *github.com/LiteLDev/bds* a legacy alias read as it with the same variant. Either takes the variants *windows* and *linux*, the build of the server that it needs, and no other; in an entry of the side *client* it takes none. A program that writes a package file writes the game dependency as *github.com/LiteLDev/minecraft*, with *#windows* or *#linux* when it names a build.

No two entries of the same variant have the same *side* and the same *platform*.

No entry has the key *runtime*, and no entry's *platform* is *"server"* or *"client"*: these are the keys of lip before v0.40.

An asset is a table whose *type* is one of:

[[ *type*
:[ *urls*
:[ *src*
:[ *place*
:[ *The asset is*
|  *"self"*
:  ignored
:  ignored
:  optional
:  The archive of the package file itself.
|  *"zip"*
:  required
:  ignored
:  optional
:  A ZIP archive downloaded from *urls*.
|  *"mcmod"*
:  one of the two
:  one of the two
:  not allowed
:  A ZIP archive with a LeviLamina *manifest.json* at its root, written whole into *mods/<the name in that manifest.json>/*. Each asset of this type of the entry of a modpack is written so, into the directory of its own name.
|  *"mcpack"*
:  one of the two
:  one of the two
:  not allowed
:  A ZIP archive holding one Bedrock pack, written into the pack directories its modules name (*lip-workspace*(7), "Bedrock content").
|  *"mcaddon"*
:  one of the two
:  one of the two
:  not allowed
:  A ZIP archive holding Bedrock packs, as *.mcpack* files or as directories, each written as an *"mcpack"* asset is.
|  *"mcworld"*
:  one of the two
:  one of the two
:  not allowed
:  A ZIP archive holding a Bedrock world, written into *worlds/* unless a world of its name is there.

An asset of the type *"mcmod"*, *"mcpack"*, *"mcaddon"* or *"mcworld"* has exactly one of *urls* and *src*: its ZIP archive is downloaded from *urls*, or is the file *src* of the archive of the package file itself, an *embedded asset*.

- *urls*: An array of one or more strings: HTTPS URLs of the same file, tried in order.
- *src*: A string: the path of a file in the archive of the package file. It follows the rules of "Places" for a *src* of the file form: it contains none of *\**, *?* and *[*, does not end with */*, and is not *""*.
- *place*: An array of tables, each with the required keys *src* and *dest*.

*lip-workspace*(7), "Installing and uninstalling" defines what *assets*, *preserve*, *purge* and *hooks* do.

## Places

The *src* and the *dest* of a member of *place* are */*-separated strings. They must not start with */* or with an ASCII letter and *:*, or contain *//*, a *..* segment or *\\*.

A member of *place* has one of three forms:

[[ *Form*
:[ *src*
:[ *dest*
|  Glob form
:  Contains *\**, *?* or *[*; a glob.
:  *""*, or ends with */*.
|  Directory form
:  Otherwise, is *""* or ends with */*.
:  *""*, or ends with */*.
|  File form
:  Otherwise.
:  Does not end with */*, and is not *""*.

*dest* is relative to the workspace.

## Globs

A *glob* is a POSIX *fnmatch* pattern with *FNM\_PATHNAME* and without *FNM\_PERIOD*, matched segment by segment (*\**, *?*, bracket expressions; no escape character). A *\*\** segment matches zero or more segments. A trailing */* matches directories and everything below them. A glob must not be empty, start with */*, or contain *//* or *\\*.

The globs of *preserve* and *purge* are matched against paths relative to the workspace.

# SEE ALSO

*lip-pkg*(1), *lip-package*(7), *lip-workspace*(7)

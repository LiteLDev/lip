lip-userspace(7)

# NAME

lip-userspace - the per-user directories, the cache, the data directory, and the state directory

# DESCRIPTION

This page binds *lip*, the host of its workspaces. An SDK computes no directory of the system: it uses the directories that its host gives it (*lip-sdk*(3), "Host interfaces", *Environment*), which for *lip* are those below; a launcher gives directories of its own, which are not defined here. An SDK follows "Cache" in the cache directory that its host gives.

## Directories

[[ *Directory*
:[ *Windows*
:[ *Other*
:[ *Holds*
|  *config directory*
:  *%APPDATA%\\lip*
:  *$XDG\_CONFIG\_HOME/lip*
:  The user configuration (*config.toml*(5)).
|  *cache directory*
:  *%LOCALAPPDATA%\\lip\\Cache*
:  *$XDG\_CACHE\_HOME/lip*
:  The cache.
|  *data directory*
:  *%LOCALAPPDATA%\\lip\\Data*
:  *$XDG\_DATA\_HOME/lip*
:  The system dependencies that *lip* installs ("Data directory").
|  *state directory*
:  *%LOCALAPPDATA%\\lip\\State*
:  *$XDG\_STATE\_HOME/lip*
:  The workspace list of the interface (*lip-tui*(1), "Workspaces"), and the files of the daemon (*lip-daemon*(1)) when it has no other daemon directory, whose names and content are not defined here.

On systems other than Windows, an *XDG\_\** variable that is unset, empty or not an absolute path takes its XDG <https://specifications.freedesktop.org/basedir-spec/latest/> default.

Besides these directories and the daemon directory (*lip-daemon*(1)), *lip* writes only to the workspace it operates on, to paths given as arguments, and to its installation directory as *lip-self-update*(1) defines, never to the system temporary directory. The programs that *lip* runs (*lip-workspace*(7), "Running programs"), the installers it runs (*lip-workspace*(7), "System dependencies"), and Wine, are exempt.

## Cache

The cache holds what *lip* and the SDKs downloaded, so that they need not download it again. It is shared by every process of *lip* and the SDKs that is given the same directory, at the same time. Its entries are not defined here; another process must not read meaning into them, or change them.

- A process never uses an entry that is incomplete, or whose content is not what it must be: it downloads it again. When *lip* needs the ZIP archive of a URL, and the entry of that URL is not a ZIP archive, *lip* downloads the URL again, once.
- An entry is the response for the URL as a source, a package file, the schema reference of a configuration file (*lip-tui*(1), "Schemas") or the catalogue (*lip-catalog*(7), "Files") writes it, whatever proxy was used.
- Deleting the cache directory loses nothing. An operation that uses the cache at that time may fail.

## Data directory

The data directory holds the Wine of *lip* and, on Windows, the runtime directory of the Visual C++ runtime (*lip-workspace*(7), "System dependencies"), shared by every workspace, and what *lip* downloads to install the system dependencies. Only *lip* writes to it; its entries are not defined here, and another process must not read meaning into them.

Deleting the data directory while no *lip* process runs loses nothing: *lip* installs the system dependencies again when it needs them.

## State directory

Deleting the state directory while no *lip* process runs loses nothing but the workspace list.

# SEE ALSO

*lip-cache*(1), *lip-daemon*(1), *lip-self-update*(1), *lip-tui*(1), *lip-sdk*(3), *config.toml*(5), *lip-workspace*(7)

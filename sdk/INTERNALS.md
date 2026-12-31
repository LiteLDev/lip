# What the implementations share on disk

`lip` and the SDKs for C#, Go and Java work on the same workspaces and may share a cache directory, also in different
versions. This page records the formats and mechanisms on which they must agree for that. It is not part of the
protocol: `protocol/` defines what callers and users observe, and this page may change as long as that holds and as long
as released versions still work with it. Nothing outside this repository may rely on it.

## Locks

The workspace lock is held on `.lip/lock`, and the server lock on `.lip/server.lock`. A process creates the empty file
when it is missing, opens it, and holds the lock while it keeps the file open:

| System | `lip`, C#, Go | Java |
| --- | --- | --- |
| Windows | The file is opened with a share mode of 0, which fails while a Java process has it open. | The file is opened shared, which fails while it is open with a share mode of 0, and locked whole. |
| Linux | An exclusive `flock`, and an exclusive record lock of the open file (`F_OFD_SETLK`) on the whole file. | An exclusive record lock on the whole file. |
| macOS, BSD | An exclusive `flock`. The kernel checks it against record locks. | An exclusive record lock on the whole file. |

Linux ignores a `flock` where a record lock is asked for, and the other way round. So a version of `lip` or of an SDK that
takes only the `flock` does not exclude a Java process there. A file system without record locks leaves the `flock` alone.

## State file and commit

The new state file is written to `.lip/state.json.tmp`, and renamed to `.lip/state.json`. An operation that changes the
workspace does, holding the workspace lock:

1. Create `.lip/journal` with a `Begin` record. A journal that exists is never overwritten: it is recovered first.
2. Make each change after its record was appended to the journal and flushed to the operating system.
3. Write the new state file to `.lip/state.json.tmp`.
4. Append a `Commit` record, and flush it. From here on the operation is committed.
5. Rename `.lip/state.json.tmp` to `.lip/state.json`, then complete the operation ("Recovery").

When step 5 cannot rename the file, the journal is replaced by one without the `Commit` record before the operation is
undone. An operation that changes nothing and runs no hook command writes the state file without a journal.

## Journal

`.lip/journal` is a sequence of records, each a JSON object in UTF-8 on one line ended by LF. Any other line, including a
cut-off last line, is ignored. The journal is only replaced through a temporary file that is renamed to it.

Every record has the member `op`. `path` and `to` are paths relative to the workspace, `/`-separated.

| `op` | Members | Records that |
| --- | --- | --- |
| `Begin` | `path`: `""`; `to`, optional: the time the operation started, RFC 3339 | The operation started. It is the first record. |
| `CreateDirectory` | `path` | The directory `path` was created. |
| `CreateFile` | `path` | The file `path` was created. A file that existed there was renamed by an earlier `Backup` record. |
| `Backup` | `path`, `to`, `hidden` (default `false`) | The file `path` was renamed to `to`, a path in the same directory that named nothing before. `hidden` is its Windows hidden attribute. |
| `DeleteDirectoryOnCommit` | `path` | The directory `path` is to be deleted when the operation is completed, if it is empty then. |
| `Commit` | none | The operation committed. |

Replacing a file is a `Backup` followed by a `CreateFile`; deleting one is a `Backup`.

### Recovery

The process that recovers holds the workspace lock. It completes the operation when the journal has a `Commit` record,
and undoes it otherwise.

Completing:

1. When `.lip/state.json.tmp` exists, rename it to `.lip/state.json`.
2. For each `Backup`, delete the file `to` when it exists.
3. For each `DeleteDirectoryOnCommit`, longest `path` first, delete the directory when it exists, is not a link and is
   empty.
4. Delete the journal.

What step 2 or 3 cannot delete stays in place.

Undoing, checked against the workspace as it is:

1. Delete `.lip/state.json.tmp` when it exists.
2. Undo each record from the last to the first:
   - `CreateFile`: delete `path` when it exists, unless an earlier `Backup` of the same `path` exists whose `to` no
     longer exists.
   - `Backup`: when `to` exists, delete `path` when it exists, rename `to` to `path` and, on Windows, set its hidden
     attribute to `hidden`.
   - `CreateDirectory`: delete the directory when it exists and is empty.
   - `Begin`, `DeleteDirectoryOnCommit`: nothing.
3. When every record was undone, delete the journal. Otherwise replace it by one with a `Begin` record followed by the
   records that could not be undone, in their order, and fail. A `CreateDirectory` whose `path` is above the `path` of
   such a record is not undone, and is kept too.

## Overridden files

The copy of a file that a package overrode is `.lip/overrides/<backup>`, `<backup>` being the SHA-256 that the state file
records.

## Hooks hash

`hooks_confirmed` of the state file is the lowercase hexadecimal SHA-256 of the UTF-8 octets of the JSON text that
[RFC 8785](https://www.rfc-editor.org/info/rfc8785) (JCS) makes of the object with the four members `pre_install`,
`post_install`, `pre_uninstall` and `post_uninstall` of the `hooks` of the entry, each an array of strings, empty when the
entry gives none. The state file records it for a package that an operation installs with hook commands, when the
operation may run hooks and the package needed no confirmation or the answer was yes, or when the state file before
already recorded that hash for the package of the same identity. Every other package keeps what was recorded.

## Cache

| Entry | Content |
| --- | --- |
| `http-<H>` | The body of a successful response to the GET of the URL U, following redirects. `<H>` is the lowercase hexadecimal SHA-256 of U in UTF-8, without its fragment, whatever proxy was used. |
| `http-<H>.meta` | A JSON object for a reader that revalidates the entry: `fetched`, the RFC 3339 time at which the body was last received or found unchanged; `sha256`, that of the body; and `etag` and `last_modified`, the headers of the response, when it had them. It is used only when `sha256` is that of the entry, and is written after it. |
| `<N>.tmp` | A file being written, under a name that no other process uses. |
| `self-update` | A directory that only `lip self-update` writes to, while it runs. |

- An entry is only created by renaming a `.tmp` file to it, and is never modified in place. So an entry that exists is
  complete.
- A reader that knows what the content must be checks it, and may delete the entry when it differs. An entry that must be
  a ZIP archive and is none is deleted, and downloaded again, once.
- An entry may be deleted at any time; a `.tmp` file, when no process writes it.

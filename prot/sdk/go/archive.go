// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package archive holds the file trees packages and assets are installed from
// (prot/lip-package.7.scd, "Terms" and "Local paths"): ZIP archives validated
// by content, directory archives, mounted and deferred sources, the package
// file of an archive and packing a directory into an archive.
package archive // import "github.com/LiteLDev/lip/sdk/go/archive"

import (
	"io"
)

// DirectorySource is a directory archive (prot/lip-package.7.scd, "Terms"):
// the files below a directory of the local file system, keyed by their
// '/'-separated path relative to it, in ordinal order. Links and other reparse
// points are skipped, not followed; an inaccessible directory fails the listing
// rather than being left out. Files are read where they are, when opened.
type DirectorySource struct {
	// contains filtered or unexported fields
}

// NewDirectorySource lists the files below dir.
func NewDirectorySource(dir string) (*DirectorySource, error) { panic("stub") }

// Source is a file tree. Keys are '/'-separated relative file
// paths, in the order of the source: ordinal for a directory, entry order for
// a ZIP archive, mount order for a mount.
type Source interface {
	Keys() []string
	Open(key string) (io.ReadCloser, error)
	// Size is the size of a file in bytes, when the source knows it.
	Size(key string) (int64, bool)
}

// ZipSource is the files of a ZIP archive, read strictly as
// ZIP with the same parser ValidateZip checks it with, so the entries that
// were validated are exactly the entries that are served. Its keys are the
// entries that do not end with '/', in entry order, each once; a duplicate
// name is served from its first entry. Only Stored, Deflate and Deflate64
// entries can be read, as with .NET's ZipArchive.
//
// A file archive is opened again for every use, so no handle is held in
// between; its central directory is read again when the file has changed
// (size or modification time), so it always reflects the file on disk.
type ZipSource struct {
	// contains filtered or unexported fields
}

// OpenZipFile validates the ZIP archive at path ("The local file <path>")
// and opens it as "the ZIP archive <path>".
func OpenZipFile(path string) (*ZipSource, error) { panic("stub") }

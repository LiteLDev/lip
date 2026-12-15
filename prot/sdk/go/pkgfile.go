// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package pkgfile holds the package file parser, the mod manifest reader
// and the state file store (prot/lip.toml.5.scd, prot/lip-package.7.scd, "Resolution",
// prot/state.json.5.scd, prot/lip-compatibility.7.scd, "tooth_lock.json",
// lip.schema.toml, state.schema.json).
//
// Documents are the JSON values of package doc (*doc.Object and friends);
// the results are the plain types of package pkgmodel.
package pkgfile // import "github.com/LiteLDev/lip/sdk/go/pkgfile"

import (
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
)

// ParseTOML is PackageFileParser.Parse(byte[]): reads lip.toml, a TOML file
// (prot/lip-protocol.7.scd), and parses it as a package file. A file that is not a
// TOML file of the kind the engine reads is a *FormatError whose Err is the
// *doc.TOMLError (whose Error() does not name the file).
func ParseTOML(data []byte) (*pkgmodel.Document, error) { panic("stub") }

// LoadWorkspace is LoadWorkspace on the operating system.
func LoadWorkspace(root string) (*pkgmodel.LockFile, bool, error) { panic("stub") }

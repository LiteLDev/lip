// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package ref holds package sources (prot/lip-package.7.scd, "Sources"): Ref
// and GitRef, package arguments (prot/lip.1.scd, "Package arguments"), Go
// module path checking and package name comparison.
package ref // import "github.com/LiteLDev/lip/sdk/go/ref"

// Identity is Package.GetIdentity: the id, followed by "#" and the variant
// when the variant is not "".
func Identity(id, variant string) string { panic("stub") }

// IsValidVariant reports whether variant is a valid non-empty variant.
func IsValidVariant(variant string) bool { panic("stub") }

// PackageKey is the key of a package id in a map of packages: the id
// without the white space around it, folded ASCII case-insensitively, as
// package ids are compared (prot/lip-package.7.scd, "Terms").
func PackageKey(id string) string { panic("stub") }

// PackageSpec is a remote repository source split into its parts
// (prot/lip-package.7.scd, "Sources"): "<id>[#<variant>][@<ref>]", or an
// entry of a package list ("<identity>@<version>").
type PackageSpec struct {
	ID      string
	Variant string
	// Version is the ref after "@" (a version, or another ref such as
	// "branch:main"); "" when there is none.
	Version string
}

// ParsePackageSpec parses a remote repository source
// "<repo>[#<variant>][@<ref>]" as prot/lip-package.7.scd, "Sources" defines
// it: split at the first "@", then the part before it at its first "#". ok
// is false for anything that is not a valid remote repository source: an
// invalid module path, variant or ref, a URL or a local path, or white space
// around it.
func ParsePackageSpec(raw string) (PackageSpec, bool) { panic("stub") }

// ParsePackageSpecLenient is LeviLauncher's ParsePackageSpec: white space
// around raw is dropped, then a valid remote repository source is parsed as
// ParsePackageSpec does; anything else is split leniently, at its first "@"
// and then at the first "#" before it, each part without the white space
// around it, so that a package list entry whose id, variant or version
// would not be accepted as a source (such as "a/b#C@v1") still yields its
// parts. ok is false only when the id is empty.
//
// The lenient split does not follow prot/lip-package.7.scd, "Sources":
// what it accepts beyond ParsePackageSpec is not a source, and must not be
// passed to the engine as one. Use it only to read entries that a program
// wrote, never to validate user input.
func ParsePackageSpecLenient(raw string) (PackageSpec, bool) { panic("stub") }

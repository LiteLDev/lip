package ref

import "strings"

// PackageSpec is a remote repository source split into its parts
// (protocol/lip-package.7.scd, "Sources"): "<id>[#<variant>][@<ref>]", or an
// entry of a package list ("<identity>@<version>").
type PackageSpec struct {
	ID      string
	Variant string
	// Version is the ref after "@" (a version, or another ref such as
	// "branch:main"); "" when there is none.
	Version string
}

// Identity is the identity of s: its id, followed by "#" and the variant
// when there is one.
func (s PackageSpec) Identity() string {
	return Identity(s.ID, s.Variant)
}

// ParsePackageSpec parses a remote repository source
// "<repo>[#<variant>][@<ref>]" as protocol/lip-package.7.scd, "Sources" defines
// it: split at the first "@", then the part before it at its first "#". ok
// is false for anything that is not a valid remote repository source: an
// invalid module path, variant or ref, a URL or a local path, or white space
// around it.
func ParsePackageSpec(raw string) (PackageSpec, bool) {
	r, _, ok := TryParse(raw, false)
	if !ok || r.Kind != KindSpec {
		return PackageSpec{}, false
	}
	out := PackageSpec{ID: r.Target, Variant: r.Variant}
	if r.GitRef != nil {
		out.Version = r.GitRef.String()
	}
	return out, true
}

// ParsePackageSpecLenient is LeviLauncher's ParsePackageSpec: white space
// around raw is dropped, then a valid remote repository source is parsed as
// ParsePackageSpec does; anything else is split leniently, at its first "@"
// and then at the first "#" before it, each part without the white space
// around it, so that a package list entry whose id, variant or version
// would not be accepted as a source (such as "a/b#C@v1") still yields its
// parts. ok is false only when the id is empty.
//
// The lenient split does not follow protocol/lip-package.7.scd, "Sources":
// what it accepts beyond ParsePackageSpec is not a source, and must not be
// passed to the engine as one. Use it only to read entries that a program
// wrote, never to validate user input.
func ParsePackageSpecLenient(raw string) (PackageSpec, bool) {
	spec := strings.TrimSpace(raw)
	if spec == "" {
		return PackageSpec{}, false
	}
	if s, ok := ParsePackageSpec(spec); ok {
		return s, true
	}
	head, version := spec, ""
	if at := strings.IndexByte(spec, '@'); at >= 0 {
		head, version = spec[:at], strings.TrimSpace(spec[at+1:])
	}
	id, variant := head, ""
	if hash := strings.IndexByte(head, '#'); hash >= 0 {
		id, variant = head[:hash], strings.TrimSpace(head[hash+1:])
	}
	id = strings.TrimSpace(id)
	if id == "" {
		return PackageSpec{}, false
	}
	return PackageSpec{ID: id, Variant: variant, Version: version}, true
}

// PackageKey is the key of a package id in a map of packages: the id
// without the white space around it, folded ASCII case-insensitively, as
// package ids are compared (protocol/lip-package.7.scd, "Terms").
func PackageKey(id string) string {
	return Fold(strings.TrimSpace(id))
}

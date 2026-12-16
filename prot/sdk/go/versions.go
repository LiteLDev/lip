// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package versions holds the versions of lip-sdk(3) beyond SemVer itself
// (package semver: strict SemVer 2.0.0 versions and the ranges of
// lip.toml(5)): the versions of the game, which one rule gives for the
// server and the client (prot/lip-package.7.scd, "The server";
// prot/lip-catalog.7.scd, "Compatibility of the client"), comparing
// versions, and whether a version is a prerelease.
package versions // import "github.com/LiteLDev/lip/sdk/go/versions"

// GameVersion is a build of the game read as versions of its package
// (ParseGame).
type GameVersion struct {
	// Build is the build as given, such as "1.21.130.4" or "1.26.70.03".
	Build string `json:"build"`
	// Release is a.b.c, leading zeros dropped.
	Release string `json:"release"`
	// Patch is a.b.c-patch.d, or "" when the build has no d.
	Patch string `json:"patch,omitempty"`
}

// Versions are the versions of the package of the game that the build is:
// Release, then Patch when there is one.
func (g GameVersion) Versions() []string { panic("stub") }

// ParseGame reads a build of the game, of the server or of the client, as
// the versions of the package of the game: a build is three or four decimal
// numbers a.b.c[.d] separated by ".", optionally after one "v" or "V", as
// given (white space is not trimmed). It is the release a.b.c and, when it
// has d, the patch a.b.c-patch.d, leading zeros dropped. When c is 1000 or
// more it packs the patch: c is c/100 and d is c%100, whatever the fourth
// number is, and a build of three numbers has a patch then ("1.21.13001" is
// 1.21.130 and 1.21.130-patch.1). ok is false for anything else.
func ParseGame(build string) (g GameVersion, ok bool) { panic("stub") }

// GameSatisfies reports whether a build of the game satisfies the range of a
// dependency on the game (prot/lip-catalog.7.scd, "Compatibility of the
// client"): its release does, or, for a range that contains "-patch"
// (compared exactly), its patch does. A string that is not a build
// (ParseGame), or a range that is not valid, is satisfied by nothing.
func GameSatisfies(build, rng string) bool { panic("stub") }

// Satisfies reports whether a strict SemVer version satisfies a version
// range of lip.toml(5); false when either is not valid.
func Satisfies(version, rng string) bool { panic("stub") }

// Compare compares two strict SemVer versions by precedence: -1, 0 or 1.
// A version that is not valid is lower than any valid one; two of them
// compare as strings.
func Compare(a, b string) int { panic("stub") }

// IsPrerelease reports whether a strict SemVer version has a prerelease
// part (such as "-rc.1" or "-patch.3"); false when it is not valid.
func IsPrerelease(version string) bool { panic("stub") }

// IsStable reports whether a strict SemVer version is valid and has no
// prerelease part.
func IsStable(version string) bool { panic("stub") }

// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API (protocol/lip-protocol.7.scd). What the declarations do is
// defined by protocol/lip-sdk.3.scd and the other pages of protocol/.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (protocol/ has no go.mod).

// Package versions provides SemVer versions, version ranges and game versions
// (protocol/lip-sdk.3.scd, "versions").
package versions // import "github.com/LiteLDev/lip/sdk/go/versions"

// SemVer is a parsed SemVer 2.0.0 version without a leading "v".
type SemVer struct {
	Major      int64    `json:"major"`
	Minor      int64    `json:"minor"`
	Patch      int64    `json:"patch"`
	Prerelease []string `json:"prerelease"`
	Build      []string `json:"build"`
}

// GameVersion is a build of the game (protocol/lip-sdk.3.scd, "Game versions";
// protocol/lip-package.7.scd, "Game versions").
type GameVersion struct {
	Build     string  `json:"build"`
	Release   string  `json:"release"`
	Patch     *string `json:"patch,omitempty"`
	BuildHint string  `json:"buildHint"`
	Preview   bool    `json:"preview"`
}

// Parse parses a strict SemVer 2.0.0 version without a leading "v".
func Parse(version string) (SemVer, bool) { panic("stub") }

// Compare compares two SemVer versions by precedence: negative, 0 or positive.
func Compare(a, b string) int { panic("stub") }

// IsPrerelease reports whether version is a prerelease
// (protocol/lip-catalog.7.scd, "Versions and variants").
func IsPrerelease(version string) bool { panic("stub") }

// IsStable reports whether version is not a prerelease
// (protocol/lip-catalog.7.scd, "Versions and variants").
func IsStable(version string) bool { panic("stub") }

// Satisfies reports whether version satisfies range (protocol/lip-package.7.scd,
// "Terms", range). An invalid range is satisfied by no version.
func Satisfies(version, rng string) bool { panic("stub") }

// ParseGame parses a build of the game, one rule for the server and the client
// (protocol/lip-package.7.scd, "Game versions").
func ParseGame(build string) (GameVersion, bool) { panic("stub") }

// GameSatisfies reports whether game satisfies a game dependency range
// (protocol/lip-package.7.scd, "Game versions").
func GameSatisfies(game GameVersion, rng string) bool { panic("stub") }

// GamesEqual reports whether two game build strings name the same build
// (protocol/lip-package.7.scd, "Game versions").
func GamesEqual(a, b string) bool { panic("stub") }

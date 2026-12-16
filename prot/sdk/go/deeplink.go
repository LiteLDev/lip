// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package deeplink parses and formats levimc:// links, the install links of
// levimc.org, which lip, LeviLauncher and LeviLauncher for Android read with
// the same grammar (prot/lip-uri.7.scd):
//
//	levimc://install/<module-path>[?variant=<variant>][&version=<semver>][&side=server|client]
//
// for example levimc://install/github.com/LiteLDev/Arke?version=0.1.6&side=client.
// Parse reads the parameters in any order; String writes them in this one.
//
// A link only ever names a catalogue mod, a version, a variant and the side of
// the game. It never installs anything by itself and never names a path.
package deeplink // import "github.com/LiteLDev/lip/sdk/go/deeplink"

// IsDeepLink reports whether arg is meant as a levimc: link, valid or
// not: it starts with the scheme, case-insensitively. arg is taken as it is
// given: white space before the scheme makes it no link.
func IsDeepLink(arg string) bool { panic("stub") }

// IsURIFlag reports whether arg is --uri or --uri=<link>, the option name
// compared case-insensitively.
func IsURIFlag(arg string) bool { panic("stub") }

// FromArgs returns the link of the command line, and whether there was one:
// the argument after --uri, the value of --uri=<link>, or else the first
// argument that is a levimc: link, as Windows passes it ("%1"). The link is
// returned as it is given, so that Parse rejects one with white space around
// it (prot/lip-uri.7.scd, "Reading a link", rule 1).
func FromArgs(args []string) (string, bool) { panic("stub") }

// Request is a parsed, validated link.
type Request struct {
	// Action is ActionInstall.
	Action string `json:"action"`
	// ModulePath is the mod's catalogue id, a Go module path with its case
	// kept, such as github.com/LiteLDev/Arke.
	ModulePath string `json:"modulePath"`
	// Version is a strict SemVer version without a leading "v", or "" for
	// the latest.
	Version string `json:"version"`
	// Variant is the package variant, or "" for the one the host prefers.
	Variant string `json:"variant"`
	// Side is SideServer, SideClient, or "" when the link names none, which
	// is the side of the program that reads it.
	Side string `json:"side"`
}

// IsServer reports whether the link is for the server, which lip installs.
func (r Request) IsServer() bool { panic("stub") }

// PackageArgument is the package argument of the link (prot/lip-uri.7.scd,
// "Reading a link"): the module path, then "#" and the variant unless it is
// the default variant, then "@" and the version when the link names one.
func (r Request) PackageArgument() string { panic("stub") }

// String is the canonical form of the link (prot/lip-uri.7.scd, "Writing a link"),
// which Parse reads back as r: levimc://install/<module path>, then the
// parameters variant, version and side that it names, in this order, their
// values percent-encoded but for the unreserved characters of RFC 3986.
func (r Request) String() string { panic("stub") }

// Parse reads and validates a levimc:// link as prot/lip-uri.7.scd, "Reading a
// link", defines. The link is read as it is given: nothing, white space
// included, is removed from it first. The order of the parameters does not
// matter.
func Parse(raw string) (Request, error) { panic("stub") }

// The declarations of the lip SDK for Go. What they do is defined by
// protocol/lip-sdk.3.scd.

// Package ids provides package ids, package specs, dependency kinds and levimc:
// links.
package ids // import "github.com/LiteLDev/lip/sdk/go/ids"

// IsValidID reports whether id is a valid package id.
func IsValidID(id string) bool { panic("stub") }

// IsValidVariant reports whether variant is a valid variant name.
func IsValidVariant(variant string) bool { panic("stub") }

// PackageKey returns the ASCII lowercased comparison key for id.
func PackageKey(id string) string { panic("stub") }

// Identity returns the package identity of id and variant.
func Identity(id, variant string) string { panic("stub") }

// DisplayID returns id without a leading "levimc.internal/".
func DisplayID(id string) string { panic("stub") }

// PackageSpec is a parsed remote repository spec <id>[#<variant>][@<version>].
type PackageSpec struct {
	ID      string  `json:"id"`
	Variant string  `json:"variant"`
	Version *string `json:"version,omitempty"`
}

// ParseSpec parses a remote repository source spec, expanding short ids; ok is
// false when spec is not valid.
func ParseSpec(spec string) (PackageSpec, bool) { panic("stub") }

// DependencyKey is a classified key of deps: Kind is "fake", "ignored",
// "virtual" or "normal".
type DependencyKey struct {
	Key       string  `json:"key"`
	Kind      string  `json:"kind"`
	Short     bool    `json:"short"`
	Expanded  string  `json:"expanded"`
	ID        *string `json:"id,omitempty"`
	Variant   *string `json:"variant,omitempty"`
	BuildHint *string `json:"buildHint,omitempty"`
	Canonical *string `json:"canonical,omitempty"`
}

// ClassifyDependency classifies a key of deps with its value. Fails with
// ERR_PKG_INVALID_ARGUMENT when the key or value is not valid.
func ClassifyDependency(key, value string) (DependencyKey, error) { panic("stub") }

// DeepLink is a parsed levimc: link: Side is "server", "client" or "".
type DeepLink struct {
	Action     string `json:"action"`
	ModulePath string `json:"modulePath"`
	Version    string `json:"version"`
	Variant    string `json:"variant"`
	Side       string `json:"side"`
}

// PackageArgument returns the package argument of the link.
func (l DeepLink) PackageArgument() string { panic("stub") }

// ParseLink parses a levimc: link. Fails with ERR_PKG_INVALID_ARGUMENT when
// link is not valid.
func ParseLink(link string) (DeepLink, error) { panic("stub") }

// FormatLink writes a levimc: link in canonical form. Returns "" and
// ERR_PKG_INVALID_ARGUMENT if the canonical link is invalid or would not
// preserve the supplied fields.
func FormatLink(link DeepLink) (string, error) { panic("stub") }

// IsLink reports whether argument is a link of the scheme levimc.
func IsLink(argument string) bool { panic("stub") }

// LinkFromArgs extracts a levimc: link from command-line arguments (--uri
// <link>, --uri=<link>, or <link>).
func LinkFromArgs(arguments []string) (string, bool) { panic("stub") }

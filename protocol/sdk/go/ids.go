// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API (protocol/lip-protocol.7.scd). What the declarations do is
// defined by protocol/lip-sdk.3.scd and the other pages of protocol/.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (protocol/ has no go.mod).

// Package ids provides package ids, package specs, dependency kinds and
// levimc: links (protocol/lip-sdk.3.scd, "ids").
package ids // import "github.com/LiteLDev/lip/sdk/go/ids"

// IsValidID reports whether id is a valid package id (protocol/lip-package.7.scd,
// "Package ids").
func IsValidID(id string) bool { panic("stub") }

// IsValidVariant reports whether variant is a valid variant name
// (protocol/lip-package.7.scd, "Terms", variant).
func IsValidVariant(variant string) bool { panic("stub") }

// PackageKey returns the ASCII lowercased comparison key for id.
func PackageKey(id string) string { panic("stub") }

// Identity returns the package identity of id and variant
// (protocol/lip-package.7.scd, "Resolution").
func Identity(id, variant string) string { panic("stub") }

// DisplayID returns id without a leading "levimc.internal/"
// (protocol/lip.1.scd, "Output").
func DisplayID(id string) string { panic("stub") }

// PackageSpec is a parsed remote repository spec <id>[#<variant>][@<version>].
type PackageSpec struct {
	ID      string  `json:"id"`
	Variant string  `json:"variant"`
	Version *string `json:"version,omitempty"`
}

// ParseSpec parses a remote repository source spec, expanding short ids; ok is
// false when spec is not valid (protocol/lip-package.7.scd, "Sources").
func ParseSpec(spec string) (PackageSpec, bool) { panic("stub") }

// DependencyKey is a classified key of deps (protocol/lip-sdk.3.scd, "Dependency
// kinds"): Kind is "fake", "ignored", "virtual" or "normal".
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

// ClassifyDependency classifies a key of deps with its value
// (protocol/lip-sdk.3.scd, "Dependency kinds"). Fails with ERR_PKG_INVALID_ARGUMENT
// when the key or value is not valid.
func ClassifyDependency(key, value string) (DependencyKey, error) { panic("stub") }

// DeepLink is a parsed levimc: link (protocol/lip-uri.7.scd): Side is "server",
// "client" or "".
type DeepLink struct {
	Action     string `json:"action"`
	ModulePath string `json:"modulePath"`
	Version    string `json:"version"`
	Variant    string `json:"variant"`
	Side       string `json:"side"`
}

// PackageArgument returns the package argument of the link
// (protocol/lip-uri.7.scd, "Opening a link").
func (l DeepLink) PackageArgument() string { panic("stub") }

// ParseLink parses a levimc: link (protocol/lip-uri.7.scd, "Reading a link").
// Fails with ERR_PKG_INVALID_ARGUMENT when link is not valid.
func ParseLink(link string) (DeepLink, error) { panic("stub") }

// FormatLink writes a levimc: link in canonical form (protocol/lip-uri.7.scd,
// "Writing a link"). Returns "" and ERR_PKG_INVALID_ARGUMENT if the
// canonical link is invalid or would not preserve the supplied fields.
func FormatLink(link DeepLink) (string, error) { panic("stub") }

// IsLink reports whether argument is a link of the scheme levimc.
func IsLink(argument string) bool { panic("stub") }

// LinkFromArgs extracts a levimc: link from command-line arguments
// (--uri <link>, --uri=<link>, or <link>; protocol/lip.1.scd, OPTIONS).
func LinkFromArgs(arguments []string) (string, bool) { panic("stub") }

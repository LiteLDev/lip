// Package ids provides package ids, package specs, dependency kinds and
// levimc: links (protocol/lip-sdk.3.scd, "Lip").
package ids

import (
	"fmt"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/internal/deeplink"
	"github.com/LiteLDev/lip/sdk/go/internal/depkind"
	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
)

// IsValidID reports whether id is a valid package id (protocol/lip-package.7.scd,
// "Package ids").
func IsValidID(id string) bool {
	return ref.CheckModulePath(id) == nil
}

// IsValidVariant reports whether variant is a valid variant name
// (protocol/lip-package.7.scd, "Terms", variant).
func IsValidVariant(variant string) bool {
	return ref.IsValidVariant(variant)
}

// PackageKey returns the ASCII lowercased comparison key for id.
func PackageKey(id string) string {
	return ref.Fold(id)
}

// Identity returns the package identity of id and variant
// (protocol/lip-package.7.scd, "Resolution").
func Identity(id, variant string) string {
	return ref.Identity(id, variant)
}

// DisplayID returns id without a leading "levimc.internal/"
// (protocol/lip.1.scd, "Output").
func DisplayID(id string) string {
	return pkgmodel.DisplayID(id)
}

// PackageSpec is a parsed remote repository spec <id>[#<variant>][@<version>].
type PackageSpec struct {
	ID      string  `json:"id"`
	Variant string  `json:"variant"`
	Version *string `json:"version,omitempty"`
}

// ParseSpec parses a remote repository source spec, expanding short ids; ok is
// false when spec is not valid (protocol/lip-package.7.scd, "Sources").
func ParseSpec(spec string) (PackageSpec, bool) {
	if spec == "" || strings.TrimSpace(spec) != spec {
		return PackageSpec{}, false
	}
	expanded := depkind.ExpandShort(spec)
	parsed, ok := ref.ParsePackageSpec(expanded)
	if !ok {
		return PackageSpec{}, false
	}
	var ver *string
	if parsed.Version != "" {
		v := parsed.Version
		ver = &v
	}
	return PackageSpec{
		ID:      parsed.ID,
		Variant: parsed.Variant,
		Version: ver,
	}, true
}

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
func ClassifyDependency(key, value string) (DependencyKey, error) {
	if key == "" {
		return DependencyKey{}, &liperr.Error{
			Code:    liperr.CodeInvalidArgument,
			Message: "dependency key must not be empty",
		}
	}
	if problem := depkind.DependencyProblem(key, value); problem != "" {
		return DependencyKey{}, &liperr.Error{
			Code:    liperr.CodeInvalidArgument,
			Message: problem,
		}
	}
	d := depkind.ClassifyDependency(key)
	out := DependencyKey{
		Key:      d.Key,
		Kind:     d.Kind.String(),
		Short:    d.Short,
		Expanded: d.Expanded,
	}
	switch d.Kind {
	case depkind.KindFake, depkind.KindIgnored:
		return out, nil
	case depkind.KindVirtual:
		id := d.ID
		hint := d.BuildHint
		canonical := d.Canonical
		out.ID = &id
		out.BuildHint = &hint
		out.Canonical = &canonical
		return out, nil
	default:
		if err := ref.CheckModulePath(d.ID); err != nil {
			return DependencyKey{}, &liperr.Error{
				Code:    liperr.CodeInvalidArgument,
				Message: fmt.Sprintf("invalid dependency id %q: %v", key, err),
				Err:     err,
			}
		}
		if d.Variant != "" && !ref.IsValidVariant(d.Variant) {
			return DependencyKey{}, &liperr.Error{
				Code:    liperr.CodeInvalidArgument,
				Message: fmt.Sprintf("invalid dependency variant %q in %q", d.Variant, key),
			}
		}
		id := d.ID
		variant := d.Variant
		out.ID = &id
		out.Variant = &variant
		return out, nil
	}
}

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
func (l DeepLink) PackageArgument() string {
	return deeplink.Request{
		Action:     l.Action,
		ModulePath: l.ModulePath,
		Version:    l.Version,
		Variant:    l.Variant,
		Side:       l.Side,
	}.PackageArgument()
}

// ParseLink parses a levimc: link (protocol/lip-uri.7.scd, "Reading a link").
// Fails with ERR_PKG_INVALID_ARGUMENT when link is not valid.
func ParseLink(link string) (DeepLink, error) {
	req, err := deeplink.Parse(link)
	if err != nil {
		return DeepLink{}, &liperr.Error{
			Code:    liperr.CodeInvalidArgument,
			Message: err.Error(),
			Err:     err,
		}
	}
	return DeepLink{
		Action:     req.Action,
		ModulePath: req.ModulePath,
		Version:    req.Version,
		Variant:    req.Variant,
		Side:       req.Side,
	}, nil
}

// Format writes the link in canonical form (protocol/lip-uri.7.scd,
// "Writing a link"). Returns "" and ERR_PKG_INVALID_ARGUMENT if the
// canonical link is invalid or would not preserve the supplied fields.
func (link DeepLink) Format() (string, error) {
	if link.Action == "" || strings.EqualFold(link.Action, deeplink.ActionInstall) {
		link.Action = deeplink.ActionInstall
	}
	raw := deeplink.Request(link).String()
	parsed, err := ParseLink(raw)
	if err != nil {
		return "", err
	}
	if parsed != link {
		return "", &liperr.Error{Code: liperr.CodeInvalidArgument, Message: "the link does not preserve its fields"}
	}
	return raw, nil
}

// IsLink reports whether argument is a link of the scheme levimc.
func IsLink(argument string) bool {
	return deeplink.IsDeepLink(argument)
}

// LinkFromArgs extracts a levimc: link from command-line arguments
// (--uri <link>, --uri=<link>, or <link>; protocol/lip.1.scd, OPTIONS).
func LinkFromArgs(arguments []string) (string, bool) {
	return deeplink.FromArgs(arguments)
}

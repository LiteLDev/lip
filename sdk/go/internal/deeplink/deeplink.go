// Package deeplink parses and formats levimc:// links, the install links of
// levimc.org, which lip, LeviLauncher and LeviLauncher for Android read with
// the same grammar (protocol/lip-uri.7.scd):
//
//	levimc://install/<module-path>[?variant=<variant>][&version=<semver>][&side=server|client]
//
// for example levimc://install/github.com/example/pkg?version=0.1.6&side=client.
// Parse reads the parameters in any order; String writes them in this one.
//
// A link only ever names a catalogue mod, a version, a variant and the side of
// the game. It never installs anything by itself and never names a path.
package deeplink

import (
	"errors"
	"fmt"
	"strings"
	"unicode/utf8"

	"github.com/LiteLDev/lip/sdk/go/internal/ref"
	"github.com/LiteLDev/lip/sdk/go/internal/semver"
)

// Scheme is the URI scheme for LeviMC install links.
const Scheme = "levimc"

// The sides a link can name. A link that names no side is for the side of
// the program that reads it: the server for lip, the client for a launcher.
const (
	SideClient = "client"
	SideServer = "server"
)

// ActionInstall is the only action: open a mod's install view.
const ActionInstall = "install"

// MaxLength bounds the link, in characters (protocol/lip-uri.7.scd, "Reading a link",
// rule 1). Real links are well under 300 bytes; the limit keeps a crafted
// argument or pipe line from being worked on at all.
const MaxLength = 2048

// Request is a parsed, validated link.
type Request struct {
	// Action is ActionInstall.
	Action string `json:"action"`
	// ModulePath is the package id, a Go module path with its case
	// kept, such as github.com/example/pkg.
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
func (r Request) IsServer() bool { return r.Side == SideServer }

// PackageArgument is the package argument of the link (protocol/lip-uri.7.scd, "Reading a
// link"): the module path, then "#" and the variant unless it is the default
// variant, then "@" and the version when the link names one.
func (r Request) PackageArgument() string {
	var b strings.Builder
	b.WriteString(r.ModulePath)
	if r.Variant != "" {
		b.WriteByte('#')
		b.WriteString(r.Variant)
	}
	if r.Version != "" {
		b.WriteByte('@')
		b.WriteString(r.Version)
	}
	return b.String()
}

// String is the canonical form of the link (protocol/lip-uri.7.scd, "Writing a link"),
// which Parse reads back as r: levimc://install/<module path>, then the
// parameters variant, version and side that it names, in this order, their
// values percent-encoded but for the unreserved characters of RFC 3986.
func (r Request) String() string {
	var b strings.Builder
	b.WriteString(Scheme)
	b.WriteString("://")
	if r.Action != "" {
		b.WriteString(r.Action)
	} else {
		b.WriteString(ActionInstall)
	}
	b.WriteByte('/')
	b.WriteString(r.ModulePath)
	sep := byte('?')
	for _, p := range [...]struct{ name, value string }{
		{"variant", r.Variant},
		{"version", r.Version},
		{"side", r.Side},
	} {
		if p.value == "" {
			continue
		}
		b.WriteByte(sep)
		sep = '&'
		b.WriteString(p.name)
		b.WriteByte('=')
		writeEscaped(&b, p.value)
	}
	return b.String()
}

// writeEscaped writes each octet of value percent-encoded, with uppercase
// hexadecimal digits, but for ASCII letters, digits, '-', '.', '_' and '~'.
func writeEscaped(b *strings.Builder, value string) {
	const hex = "0123456789ABCDEF"
	for i := 0; i < len(value); i++ {
		c := value[i]
		if 'A' <= c && c <= 'Z' || 'a' <= c && c <= 'z' || '0' <= c && c <= '9' ||
			c == '-' || c == '.' || c == '_' || c == '~' {
			b.WriteByte(c)
			continue
		}
		b.WriteByte('%')
		b.WriteByte(hex[c>>4])
		b.WriteByte(hex[c&0xf])
	}
}

// ErrNotDeepLink is returned by Parse for text that is not a levimc: link.
var ErrNotDeepLink = errors.New("not a levimc:// link")

// IsDeepLink reports whether arg is meant as a levimc: link, valid or
// not: it starts with the scheme, case-insensitively. arg is taken as it is
// given: white space before the scheme makes it no link.
func IsDeepLink(arg string) bool {
	return len(arg) > len(Scheme) && strings.EqualFold(arg[:len(Scheme)+1], Scheme+":")
}

// URIFlag is the option that names a link on the command line:
// `--uri <link>`. A bare link argument (the "%1" of older registrations) is
// read too.
const URIFlag = "--uri"

// IsURIFlag reports whether arg is --uri or --uri=<link>, the option name
// compared case-insensitively.
func IsURIFlag(arg string) bool {
	return strings.EqualFold(arg, URIFlag) ||
		len(arg) > len(URIFlag) && strings.EqualFold(arg[:len(URIFlag)+1], URIFlag+"=")
}

// FromArgs returns the link of the command line, and whether there was one:
// the argument after --uri, the value of --uri=<link>, or else the first
// argument that is a levimc: link, as Windows passes it ("%1"). The link is
// returned as it is given, so that Parse rejects one with white space around
// it (protocol/lip-uri.7.scd, "Reading a link", rule 1).
func FromArgs(args []string) (string, bool) {
	for i, a := range args {
		if strings.EqualFold(a, URIFlag) {
			if i+1 < len(args) {
				return args[i+1], true
			}
			return "", true
		}
		if IsURIFlag(a) {
			return a[len(URIFlag)+1:], true
		}
	}
	for _, a := range args {
		if IsDeepLink(a) {
			return a, true
		}
	}
	return "", false
}

// Parse reads and validates a levimc:// link as protocol/lip-uri.7.scd, "Reading a
// link", defines. The link is read as it is given: nothing, white space
// included, is removed from it first. The order of the parameters does not
// matter.
func Parse(raw string) (Request, error) {
	if !IsDeepLink(raw) {
		return Request{}, ErrNotDeepLink
	}
	// Rule 1: at most MaxLength characters, each one a URI allows, every '%'
	// starting a percent-encoded octet.
	if utf8.RuneCountInString(raw) > MaxLength {
		return Request{}, fmt.Errorf("link is longer than %d characters", MaxLength)
	}
	if err := checkURIText(raw); err != nil {
		return Request{}, err
	}
	// Rule 2: the scheme and "//".
	prefix := Scheme + "://"
	if len(raw) < len(prefix) || !strings.EqualFold(raw[:len(prefix)], prefix) {
		return Request{}, errors.New("link must start with levimc://")
	}
	// Rule 3: the fragment is not read; the query follows the first '?'.
	rest := raw[len(prefix):]
	rest, _, _ = strings.Cut(rest, "#")
	rest, query, _ := strings.Cut(rest, "?")
	// Rule 4: the action.
	authority, path, _ := strings.Cut(rest, "/")
	if !strings.EqualFold(authority, ActionInstall) {
		if authority == "" {
			return Request{}, errors.New("link has no action")
		}
		return Request{}, fmt.Errorf("unknown action %q", authority)
	}
	// Rule 5: the module path, without one '/' at its end.
	path = strings.TrimSuffix(path, "/")
	if path == "" {
		return Request{}, errors.New("link names no mod")
	}
	modulePath, ok := decode(path)
	if !ok {
		return Request{}, errors.New("link path is not percent-encoded UTF-8")
	}
	if err := ref.CheckModulePath(modulePath); err != nil {
		return Request{}, fmt.Errorf("invalid mod id: %w", err)
	}
	// Rule 6: the parameters.
	var version, variant, side string
	var versionSeen, variantSeen, sideSeen bool
	for _, part := range strings.Split(query, "&") {
		if part == "" {
			continue
		}
		k, v, _ := strings.Cut(part, "=")
		name, ok1 := decode(k)
		value, ok2 := decode(v)
		if !ok1 || !ok2 {
			return Request{}, errors.New("link query is not percent-encoded UTF-8")
		}
		switch name {
		case "version":
			if versionSeen {
				return Request{}, errors.New("version is given more than once")
			}
			versionSeen = true
			if value != "" {
				if _, err := semver.Parse(value); err != nil {
					return Request{}, fmt.Errorf("version %q is not a SemVer version such as 1.2.3", value)
				}
			}
			version = value
		case "variant":
			if variantSeen {
				return Request{}, errors.New("variant is given more than once")
			}
			variantSeen = true
			if value != "" && !ref.IsValidVariant(value) {
				return Request{}, fmt.Errorf("invalid variant %q", value)
			}
			variant = value
		case "side":
			if sideSeen {
				return Request{}, errors.New("side is given more than once")
			}
			sideSeen = true
			// Compared case-sensitively; the empty value is invalid too.
			if value != SideServer && value != SideClient {
				return Request{}, fmt.Errorf("side %q is neither server nor client", value)
			}
			side = value
		}
	}
	return Request{Action: ActionInstall, ModulePath: modulePath, Version: version, Variant: variant, Side: side}, nil
}

// checkURIText reports an error unless every character of s is one that RFC
// 3986 allows in a URI, and every '%' starts a percent-encoded octet.
func checkURIText(s string) error {
	for i := 0; i < len(s); i++ {
		c := s[i]
		switch {
		case 'A' <= c && c <= 'Z', 'a' <= c && c <= 'z', '0' <= c && c <= '9':
		case strings.IndexByte("-._~:/?#[]@!$&'()*+,;=", c) >= 0:
		case c == '%':
			if i+2 >= len(s) || !isHex(s[i+1]) || !isHex(s[i+2]) {
				return errors.New("link has a '%' that starts no percent-encoded octet")
			}
			i += 2
		case c <= ' ' || c == 0x7f:
			return errors.New("link contains a space or control character")
		default:
			return fmt.Errorf("link contains %q, which a URI does not allow unless it is percent-encoded", rune(c))
		}
	}
	return nil
}

func isHex(c byte) bool {
	return '0' <= c && c <= '9' || 'a' <= c && c <= 'f' || 'A' <= c && c <= 'F'
}

// decode decodes the percent-encoded octets of a URI component, which
// checkURIText has checked, and reports whether the result is valid UTF-8.
// '+' is itself, not a space: a SemVer version's build metadata uses it.
func decode(component string) (string, bool) {
	if !strings.Contains(component, "%") {
		return component, utf8.ValidString(component)
	}
	b := make([]byte, 0, len(component))
	for i := 0; i < len(component); i++ {
		c := component[i]
		if c == '%' && i+2 < len(component) {
			b = append(b, unhex(component[i+1])<<4|unhex(component[i+2]))
			i += 2
			continue
		}
		b = append(b, c)
	}
	return string(b), utf8.Valid(b)
}

func unhex(c byte) byte {
	switch {
	case '0' <= c && c <= '9':
		return c - '0'
	case 'a' <= c && c <= 'f':
		return c - 'a' + 10
	default:
		return c - 'A' + 10
	}
}

// Package ids holds what the SDK knows of package ids beyond their syntax
// (which package ref checks): the kinds of the keys of "deps"
// (protocol/lip-package.7.scd, "Dependency kinds"), the short keys of
// github.com/LiteLDev packages, the virtual dependency on the game and its
// legacy alias, the fake dependencies (the markers @modpack and @library),
// and where the versions of a package are listed: the versions of the game
// for the game, the git version tags of its source for any other package.
//
// Package specs ("<id>[#<variant>][@<ref>]") are package ref
// (ref.ParsePackageSpec), and levimc:// links package deeplink; together
// with this package they are the module ids of lip-sdk(3).
package depkind

import "strings"

// ModpackKey is the fake dependency that marks the entry of a modpack, and
// ModpackRange its only value (lip.toml(5), "Keys"). A fake dependency is
// never resolved.
const (
	ModpackKey   = "@modpack"
	ModpackRange = "*"
)

// LibraryKey is the fake dependency that marks a prerequisite library, and
// LibraryRange its only value. It is a marker only: it has no effect on
// resolution; the catalogue and the launchers may class the package as a
// library. The packages of ImplicitLibraries are read as if they declared
// it.
const (
	LibraryKey   = "@library"
	LibraryRange = "*"
)

// ImplicitLibraries are the ids of packages whose package files are read as
// if their entries declared LibraryKey = LibraryRange: an implicit
// "@library" dependency. The list is transitional, until these packages
// declare "@library" themselves. Like "@library" itself, it is a marker
// only, with no effect on resolution.
var ImplicitLibraries = []string{
	"github.com/LiteLDev/LeviLamina",
	"github.com/LiteLDev/CrashLogger",
	"github.com/LiteLDev/bedrock-runtime-data",
	"github.com/LiteLDev/PeEditor",
	"github.com/LiteLDev/PreLoader",
}

// HasImplicitLibrary reports whether the entries of the package of an id
// (or identity, with "#<variant>") are read as if they declared
// LibraryKey (protocol/lip-package.7.scd, "Dependency kinds", the transitional
// rule): the id is one of ImplicitLibraries, compared as package ids are
// (without the white space around it, ASCII case-insensitively).
func HasImplicitLibrary(id string) bool {
	id = strings.TrimSpace(id)
	if i := strings.IndexByte(id, '#'); i >= 0 {
		id = id[:i]
	}
	for _, l := range ImplicitLibraries {
		if equalFold(id, l) {
			return true
		}
	}
	return false
}

// MinecraftID is the virtual dependency on the game of the workspace's side:
// the canonical name of the game, compared ASCII case-insensitively, with
// the variant "" or a build of the server game (BuildHintWindows,
// BuildHintLinux; the client takes only ""). It names no repository and no
// archive: the game that the host reports for the workspace (host
// GameProvider) satisfies it.
const MinecraftID = "github.com/LiteLDev/minecraft"

// BDSID is the legacy alias of MinecraftID: a dependency on BDSID#<v>,
// compared ASCII case-insensitively, is read as one on MinecraftID#<v>, with
// the same variants. Writers write MinecraftID (Dependency.Canonical).
const BDSID = "github.com/LiteLDev/bds"

// ShortPrefix is what a short key stands for: a key without "/" ("bds",
// "LeviLamina#client") is ShortPrefix followed by the key.
const ShortPrefix = "github.com/LiteLDev/"

// Build hints: the variants of a virtual key (MinecraftID#<hint>, or
// BDSID#<hint>), the build of the server game that the host installs.
const (
	BuildHintWindows = "windows"
	BuildHintLinux   = "linux"
)

// DependencyKind is the kind of a key of "deps".
type DependencyKind int

const (
	// KindNormal is a package, resolved from the git version tags of its
	// source (or, for a project of CurseForge, its files).
	KindNormal DependencyKind = iota
	// KindFake is a marker: exactly ModpackKey or LibraryKey,
	// compared case-sensitively. Never resolved.
	KindFake
	// KindVirtual is the game (MinecraftID, or its alias BDSID): never
	// resolved from a repository; the host's game satisfies it.
	KindVirtual
	// KindIgnored is any other key that starts with "@" ("@foo",
	// "@Modpack"): ignored, whatever its value.
	KindIgnored
)

// String is the name of the kind as the protocol writes it: "normal",
// "fake", "virtual" or "ignored".
func (k DependencyKind) String() string {
	switch k {
	case KindFake:
		return "fake"
	case KindVirtual:
		return "virtual"
	case KindIgnored:
		return "ignored"
	}
	return "normal"
}

// Dependency is a key of "deps" classified (ClassifyDependency).
type Dependency struct {
	// Kind is the kind of the key.
	Kind DependencyKind
	// Key is the key as written.
	Key string
	// Short is whether the key is a short key, one without "/", which
	// Expanded writes in full.
	Short bool
	// Expanded is the key with a short key expanded (ExpandShort), the
	// variant kept; the key itself otherwise.
	Expanded string
	// ID is the package id that the key depends on: MinecraftID for a
	// virtual key, whether it is written as minecraft or as bds; the id of
	// Expanded, without its variant, for a normal key; "" for a fake or an
	// ignored key.
	ID string
	// Canonical is a virtual key as writers write it: MinecraftID, then
	// "#" and the build hint when there is one (bds#linux is
	// github.com/LiteLDev/minecraft#linux); "" for the other kinds.
	Canonical string
	// Variant is the variant of a normal key ("" for the default); "" for
	// the other kinds.
	Variant string
	// Alias is whether a virtual key is written as the legacy alias BDSID.
	Alias bool
	// BuildHint is the build hint of a virtual key: its variant
	// (BuildHintWindows, BuildHintLinux), "" without one; "" for the other
	// kinds.
	BuildHint string
}

// IsFake reports whether a key of "deps" starts with "@" and so names no
// package: a marker (KindFake: ModpackKey, LibraryKey) or, for any other,
// ignored (KindIgnored).
func IsFake(key string) bool { return strings.HasPrefix(key, "@") }

// IsShort reports whether a key of "deps" (or a package argument) is a short
// key: neither fake nor empty, and its id (before "#" and "@") has no "/"
// and no ":".
func IsShort(key string) bool {
	if key == "" || IsFake(key) {
		return false
	}
	id := key
	if k := strings.IndexAny(id, "#@"); k >= 0 {
		id = id[:k]
	}
	return id != "" && !strings.ContainsAny(id, "/:")
}

// ExpandShort is a short key (IsShort) written in full: ShortPrefix and the
// key, as written ("bds#linux" is "github.com/LiteLDev/bds#linux"). Any
// other key is returned as it is.
func ExpandShort(key string) string {
	if !IsShort(key) {
		return key
	}
	return ShortPrefix + key
}

// ClassifyDependency classifies a key of "deps" (protocol/lip-package.7.scd,
// "Dependency kinds"), in this order: a key that starts with "@" (IsFake),
// KindFake when it is exactly ModpackKey or LibraryKey and KindIgnored
// otherwise; a short key,
// expanded (ExpandShort) and then classified again; a virtual key, whose
// id, without its variant, is MinecraftID or BDSID, compared ASCII
// case-insensitively; and a normal key, any other. A virtual key is never
// resolved from a repository, whatever its variant; one whose variant is
// not valid is rejected (DependencyProblem).
func ClassifyDependency(key string) Dependency {
	d := Dependency{Key: key, Expanded: key}
	if IsFake(key) {
		d.Kind = KindIgnored
		if key == ModpackKey || key == LibraryKey {
			d.Kind = KindFake
		}
		return d
	}
	if IsShort(key) {
		d.Short = true
		d.Expanded = ExpandShort(key)
	}
	id, variant, _ := strings.Cut(d.Expanded, "#")
	switch {
	case equalFold(id, MinecraftID), equalFold(id, BDSID):
		d.Kind, d.ID, d.Alias, d.BuildHint = KindVirtual, MinecraftID, equalFold(id, BDSID), variant
		d.Canonical = MinecraftID
		if variant != "" {
			d.Canonical += "#" + variant
		}
	default:
		d.Kind, d.ID, d.Variant = KindNormal, id, variant
	}
	return d
}

// IsGame reports whether a key of "deps", or a source, depends on the game:
// it is virtual (ClassifyDependency), whatever its variant and ref.
func IsGame(key string) bool {
	key = strings.TrimSpace(key)
	if i := strings.IndexByte(key, '@'); i > 0 {
		key = key[:i]
	}
	return ClassifyDependency(key).Kind == KindVirtual
}

// FakeDependencyProblem is why a member of "deps" with a fake key is not
// valid, or "" when it is valid: the value of ModpackKey must be
// ModpackRange, and that of LibraryKey LibraryRange; any other fake key is
// ignored, whatever its value.
func FakeDependencyProblem(key, value string) string {
	want := ""
	switch key {
	case ModpackKey:
		want = ModpackRange
	case LibraryKey:
		want = LibraryRange
	default:
		return ""
	}
	if value != want {
		return "the value of '" + key + "' must be \"" + want + "\", not '" + value + "'"
	}
	return ""
}

// VirtualDependencyProblem is why a virtual key (ClassifyDependency) is not
// valid, or "" when it is valid: its variant, the build hint, is "",
// BuildHintWindows or BuildHintLinux, for MinecraftID and its alias BDSID
// alike. Whether the side of the workspace takes the build hint (the client
// takes only "") is not checked here.
func VirtualDependencyProblem(key string) string {
	d := ClassifyDependency(key)
	if d.Kind != KindVirtual {
		return ""
	}
	switch d.BuildHint {
	case "", BuildHintWindows, BuildHintLinux:
		return ""
	}
	return "'" + key + "' names the build '" + d.BuildHint + "' of the game: the builds are '" +
		BuildHintWindows + "' and '" + BuildHintLinux + "'"
}

// DependencyProblem is why a member of "deps" is not valid as its kind
// (FakeDependencyProblem, VirtualDependencyProblem), or "": besides, a key
// that does not start with "@" must not have a "#" with nothing after
// it ("LeviLamina#"); the default variant is written without the
// "#". The syntax of the id of a normal key is checked by package ref, not
// here.
func DependencyProblem(key, value string) string {
	if IsFake(key) {
		return FakeDependencyProblem(key, value)
	}
	if _, variant, found := strings.Cut(key, "#"); found && variant == "" {
		return "'" + key + "' has a '#' with no variant after it: the default variant is written without the '#'"
	}
	return VirtualDependencyProblem(key)
}

// VersionSource is where the versions of a package id are listed.
type VersionSource int

const (
	// SourceGit: the version tags of its repository (protocol/lip-package.7.scd,
	// "Remote repositories"), or for a project of CurseForge its files; for
	// every package but the game, github.com/LiteLDev included.
	SourceGit VersionSource = iota
	// SourceGame: the versions of the game (catalog.Client.GameVersions);
	// neither the catalogue nor a repository is read.
	SourceGame
)

// String is "git" or "game".
func (s VersionSource) String() string {
	if s == SourceGame {
		return "game"
	}
	return "git"
}

// VersionSourceOf is where the versions of a package id are listed: the
// game for MinecraftID and BDSID (compared ASCII case-insensitively, a
// short id expanded first); the git version tags of its source for any
// other id. The catalogue may list the versions of a package
// (catalog.Client.PackageVersions) for an interface, never for resolution.
func VersionSourceOf(id string) VersionSource {
	id = strings.TrimSpace(id)
	if i := strings.IndexAny(id, "#@"); i >= 0 {
		id = id[:i]
	}
	id = ExpandShort(id)
	if equalFold(id, MinecraftID) || equalFold(id, BDSID) {
		return SourceGame
	}
	return SourceGit
}

func equalFold(a, b string) bool {
	if len(a) != len(b) {
		return false
	}
	for i := 0; i < len(a); i++ {
		x, y := a[i], b[i]
		if 'A' <= x && x <= 'Z' {
			x += 'a' - 'A'
		}
		if 'A' <= y && y <= 'Z' {
			y += 'a' - 'A'
		}
		if x != y {
			return false
		}
	}
	return true
}

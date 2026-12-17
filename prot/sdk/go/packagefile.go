// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package packagefile is the package file lip.toml (prot/lip.toml.5.scd),
// parsed, selected and written; the model of the state file
// (prot/state.json.5.scd); the names of the files of the .lip directory
// (prot/lip-workspace.7.scd, "The .lip directory"); lip pkg init and lip pkg
// migrate (prot/lip-pkg.1.scd, prot/lip-compatibility.7.scd, "lip pkg
// migrate"); and the editor of a package file: drafts, their checks, the
// ranges it offers, and what it predicts of an installation.
//
// The documents it reads and writes as written are values of package doc
// (*doc.Object and friends). Writers write the game dependency as
// "github.com/LiteLDev/minecraft[#<build>]"; readers also accept the legacy
// alias "github.com/LiteLDev/bds[#<build>]", a build being "", "windows" or
// "linux".
package packagefile // import "github.com/LiteLDev/lip/sdk/go/packagefile"

import (
	"github.com/LiteLDev/lip/sdk/go/catalog"
	"github.com/LiteLDev/lip/sdk/go/doc"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/semver"
)

const (
	// FileName is the package file at the root of a package.
	FileName = "lip.toml"
	// Format is the format of the package file and the state file.
	Format = 4
	// FormatKey is the key of the format in both files.
	FormatKey = "format"
	// ToothFileName is the package file of formats 1 to 3
	// (prot/lip-compatibility.7.scd, "tooth.json").
	ToothFileName = "tooth.json"

	// LipDirectory is the directory of lip's own files in a workspace.
	LipDirectory = ".lip"
	// StateFileName is the state file in LipDirectory.
	StateFileName = "state.json"
	// StagedStateFileName is the state file being written, in LipDirectory.
	StagedStateFileName = "state.json.tmp"
	// MutexFileName is the workspace lock in LipDirectory.
	MutexFileName = "lock"
	// ServerLockFileName is the server lock in LipDirectory.
	ServerLockFileName = "server.lock"
	// JournalFileName is the journal in LipDirectory (prot/journal.5.scd).
	JournalFileName = "journal"
	// OverridesDirectory holds the backups of overridden files, in
	// LipDirectory.
	OverridesDirectory = "overrides"

	// SideServer and SideClient are the sides of an entry.
	SideServer = "server"
	SideClient = "client"
)

// The types of assets (prot/lip.toml.5.scd, "Keys").
const (
	AssetSelf    = pkgmodel.AssetSelf
	AssetZip     = pkgmodel.AssetZip
	AssetMcmod   = pkgmodel.AssetMcmod
	AssetMcpack  = pkgmodel.AssetMcpack
	AssetMcaddon = pkgmodel.AssetMcaddon
	AssetMcworld = pkgmodel.AssetMcworld
)

// AssetType is the "type" of an asset: pkgmodel.AssetType.
type AssetType = pkgmodel.AssetType

// FormatError is a package file, or an entry of one, that is not valid
// (prot/lip.toml.5.scd).
type FormatError struct {
	// Message is the message for the user.
	Message string
	// Newer marks a package file of a format newer than this SDK knows, which
	// updating it helps.
	Newer bool
	// Err is the cause; nil when none.
	Err error
}

func (e *FormatError) Error() string { panic("stub") }
func (e *FormatError) Unwrap() error { panic("stub") }

// StateFormatError is a state file that exists but cannot be read
// (prot/state.json.5.scd).
type StateFormatError struct {
	// Message is the message for the user.
	Message string
	// OtherFormat marks a state file of another format: its "format" is an
	// integer other than 4, or its top level uses the older key names
	// ("platform" for the side, "runtime" for the platform).
	OtherFormat bool
	// Err is what is wrong.
	Err error
}

func (e *StateFormatError) Error() string { panic("stub") }
func (e *StateFormatError) Unwrap() error { panic("stub") }

// Document is a package file (prot/lip.toml.5.scd), or the one
// prot/lip-compatibility.7.scd, "tooth.json" derives from a tooth.json for an
// environment.
type Document struct {
	Format int
	// ID is the package id, a Go module path.
	ID string
	// Version is the version of the package: a strict SemVer 2.0.0 version
	// without a leading "v".
	Version string
	// Info is information for people, unused by the engine; nil when absent.
	Info *Info
	// Variants are the entries of each variant ("" for the default variant),
	// in document order.
	Variants []VariantEntries
	// Raw is the package file as read (for lip.toml) or the derived one; a
	// *doc.Object when set.
	Raw any
}

// SelectEntry is the entry of a variant whose side and platform are those of
// the environment (prot/lip-package.7.scd, "Resolution" step 2), or nil.
func (d *Document) SelectEntry(variant, side, platform string) *Entry { panic("stub") }

// VariantEntries are the entries of one variant.
type VariantEntries struct {
	Name    string
	Entries []Entry
}

// Info is the "info" of a package file.
type Info struct {
	Name        string
	Description string
	Tags        []string
	// Logo is an https URL of the logo image.
	Logo string
}

// Entry is an entry of a variant (prot/lip.toml.5.scd, "Keys").
type Entry struct {
	// Side is "server" or "client".
	Side string
	// Platform is a .NET runtime identifier.
	Platform string
	// Deps are the "deps", in document order, without the fake
	// dependencies (keys starting with "@") and the game dependency.
	// "@library" = "*" is a marker only; a fake dependency other than
	// "@modpack" and "@library" is ignored, whatever its value.
	Deps []Dep
	// Modpack is whether "deps" has the fake dependency "@modpack".
	Modpack bool
	// Game is the version range of the game dependency of the entry (the key
	// github.com/LiteLDev/minecraft[#<build>], or the legacy alias
	// github.com/LiteLDev/bds[#<build>], in "deps"), or "" when it has none.
	Game string
	// GameVariant is the variant of the game dependency: the build of the
	// game for the server, "", "windows" or "linux". Another variant, or a
	// variant in a client entry, makes the package file invalid.
	GameVariant string
	Assets      []Asset
	// Preserve and Purge are the "preserve" and "purge" globs.
	Preserve []string
	Purge    []string
	Hooks    Hooks
	// Raw is the entry as written, which the state file records; a
	// *doc.Object when set.
	Raw any
}

// Dep is a dependency: a source key ("<id>" or "<id>#<variant>", possibly
// with "@<ref>") and a version range.
type Dep struct {
	Key   string
	Range string
}

// Asset is an asset of an entry.
type Asset struct {
	Type AssetType
	// URLs are where the archive is downloaded from, in order of preference.
	URLs []string
	// Src is the file of the archive of the package that an embedded asset
	// is; "" when none.
	Src   string
	Place []Placement
}

// Placement is a member of the "place" of an asset (prot/lip.toml.5.scd,
// "Places").
type Placement struct {
	Src  string
	Dest string
}

// Hooks are the "hooks" of an entry.
type Hooks struct {
	PreInstall    []string
	PostInstall   []string
	PreUninstall  []string
	PostUninstall []string
}

// Parse reads lip.toml, a TOML file, renders its templates and parses it as a
// package file (prot/lip.toml.5.scd). The error is a *FormatError.
func Parse(data []byte) (*Document, error) { panic("stub") }

// ParseWritten parses a package file as written (a *doc.Object read from
// lip.toml, templates not rendered): it renders its templates and parses it.
// The error is a *FormatError.
func ParseWritten(written *doc.Object) (*Document, error) { panic("stub") }

// CheckDocument is why the package file as written is not valid, with its
// templates rendered, as lip says it; "" when it is valid.
func CheckDocument(written *doc.Object) string { panic("stub") }

// LockFile is the state file (prot/state.json.5.scd).
type LockFile struct {
	Format int
	// Side is "server" or "client".
	Side string
	// Platform is a .NET runtime identifier.
	Platform string
	// Game is the game of the workspace as the game provider of the host
	// installed it last (prot/state.json.5.scd, game); nil when none is
	// recorded.
	Game *LockedGame
	// Packages are in installation order.
	Packages []LockedPackage
}

// LockedGame is the game of a workspace in the state file. It is not a
// package.
type LockedGame struct {
	// Build is the build of the game, such as "1.21.130.3".
	Build string
	// BuildHint is "", "windows" or "linux": the build of the server ("" is
	// "windows" in a workspace of the server); "" in an instance.
	BuildHint string
}

// LockedPackage is an installed package in the state file.
type LockedPackage struct {
	// Manifest is its package file as prot/lip-package.7.scd, "Resolution"
	// read it (for a package read from a tooth.json, the derived one); a
	// *doc.Object when set.
	Manifest any
	// Variant is the variant of its source.
	Variant string
	// Explicit is whether a request named it (as opposed to a dependency).
	Explicit bool
	// Ref is the source of the request or the key of the dependency it was
	// resolved for; a local path as the file: URI of its absolute path.
	Ref string
	// Commit is, for a package from a remote repository, the commit its
	// archive was at (lowercase hex); "" when absent.
	Commit string
	// Files are the owned files, workspace-relative, '/'-separated and in the
	// mods/ form.
	Files []string
	// Overrides are the files of other installed packages that this package
	// overrode, backed up under .lip/overrides/; nil when it overrode none.
	Overrides []FileOverride
	// Worlds are the world directories (workspace-relative, '/'-separated)
	// that its "mcworld" assets went to.
	Worlds []string
	// HooksConfirmed is the hooks hash of the package whose hook commands the
	// user let run; "" when none.
	HooksConfirmed string
}

// FileOverride is one file of another installed package that a package
// overrode (the state file's "overrides").
type FileOverride struct {
	// Path is the workspace-relative, '/'-separated path of the file.
	Path string
	// Owner is the identity of the package that owned the file before.
	Owner string
	// Backup is the SHA-256 (64 lowercase hex digits) of the saved copy in
	// .lip/overrides/<Backup>.
	Backup string
	// Executable is whether the saved copy had mode 0755 off Windows.
	Executable bool
}

// LoadState reads the state file of a workspace; ok is false when the
// workspace has none. A state file that cannot be read is a
// *StateFormatError.
func LoadState(root string) (lf *LockFile, ok bool, err error) { panic("stub") }

// ParseState reads the text of a state file; path names it in messages.
func ParseState(data []byte, path string) (*LockFile, error) { panic("stub") }

// MarshalState writes a state file as lip writes it.
func MarshalState(lf *LockFile) []byte { panic("stub") }

// Init writes lip.toml in a directory as lip pkg init does
// (prot/lip-pkg.1.scd, "lip pkg init"): a package file with exactly the
// members { "format": 4, "id": id, "version": "0.1.0", "variants": { "": [ {
// "side": "server", "platform": "win-x64" } ] } }. It fails, writing nothing,
// when id is not a package id, or when lip.toml exists. The host asks the
// user for id.
func Init(directory, id string) error { panic("stub") }

// Asker asks the user for a value that lip pkg migrate needs: it asks
// question until check returns "" for the answer, and returns that answer.
// It returns an error when the user cannot be asked (such as when standard
// input or standard error is not a terminal), which makes the migration
// fail, naming the value.
type Asker func(question string, check func(answer string) string) (string, error)

// Migrate migrates the tooth.json of a directory to a lip.toml as lip pkg
// migrate does (prot/lip-compatibility.7.scd, "lip pkg migrate"): it writes
// lip.toml atomically, through lip.toml.tmp, then deletes tooth.json, and
// returns the notes, which the host shows as warnings. When lip.toml exists,
// or tooth.json is missing or is not one that "tooth.json" reads, or a
// question cannot be asked, it fails and changes nothing.
func Migrate(directory string, ask Asker) ([]string, error) { panic("stub") }

// MigrateTooth is the package file migrated from the text of a tooth.json of
// format 1, 2 or 3 (prot/lip-compatibility.7.scd, "lip pkg migrate"),
// written as TOML, with the notes on everything dropped or converted with
// another meaning. Missing values are asked for through ask. A game
// dependency github.com/LiteLDev/bds[#<build>] is written as
// github.com/LiteLDev/minecraft[#<build>] ("bds#linux" becomes
// "minecraft#linux"; a client entry drops the build), unless the entry names
// minecraft already.
func MigrateTooth(tooth []byte, ask Asker) (text []byte, notes []string, err error) {
	panic("stub")
}

// PackageFileText is a lip.toml as the editor read it: its path, and, when
// it exists, its text and its value as written, templates not rendered.
type PackageFileText struct {
	Path string
	// Text is the text of the file, without a byte order mark; nil when the
	// file does not exist.
	Text *string
	// Written is the value of the text; nil when the file does not exist.
	Written *doc.Object
	// BOM is whether the file starts with a UTF-8 byte order mark.
	BOM bool
}

// Exists reports whether the file existed when it was read.
func (f *PackageFileText) Exists() bool { panic("stub") }

// ReadFile reads the lip.toml of a directory; one that does not exist has no
// text. The error is a *doc.TOMLError when it is not a TOML file that
// represents a JSON object, and another error when it cannot be read.
func ReadFile(directory string) (*PackageFileText, error) { panic("stub") }

// ParseFileText is the PackageFileText of the bytes of a lip.toml at path.
func ParseFileText(path string, data []byte) (*PackageFileText, error) { panic("stub") }

// PackageFileUpdate is what the editor writes to lip.toml: the text, and
// whether it keeps the text of the file that was read, its comments among
// it, where the values did not change.
type PackageFileUpdate struct {
	Text      string
	KeepsText bool
	Changed   bool
}

// UpdateFile is the text to write for a draft: for a file that exists, its
// text changed as little as it can be, or written whole when it cannot be;
// otherwise written whole.
func UpdateFile(file *PackageFileText, draft *PackageDraft) (PackageFileUpdate, error) {
	panic("stub")
}

// Unchanged reports whether the file is still as it was read: false when it
// was changed, created or deleted since.
func Unchanged(file *PackageFileText) bool { panic("stub") }

// WriteFile writes the text to the file atomically (prot/lip-protocol.7.scd,
// "Files"): to a file next to it that then replaces it. A byte order mark
// that the file had is kept.
func WriteFile(file *PackageFileText, text string) error { panic("stub") }

// DraftError is a lip.toml that cannot be edited as a PackageDraft: a key of
// prot/lip.toml.5.scd holds a value of another type than the one it must
// have, which the editor has no field for, or the file is of another format.
type DraftError struct{ Message string }

func (e *DraftError) Error() string { panic("stub") }

// PackageDraft is what the user edits of a package file (prot/lip.toml.5.scd,
// "Keys"), as written: each string is the template as written, not its
// rendering. An empty optional text stands for a key that is not written.
//
// A draft read from a lip.toml (ReadDraft) keeps the value it was read from
// in its entries, assets and places, so that ToJSON changes only what the
// draft changed: keys that the draft has no field for keep their values.
type PackageDraft struct {
	ID          string
	Version     string
	Name        string
	Description string
	Tags        []string
	Logo        string
	Variants    []*VariantDraft
}

// NewDraft is what lip pkg init writes (prot/lip-pkg.1.scd), with the id
// given: the version 0.1.0 and one entry of the default variant for the
// server on win-x64.
func NewDraft(id string) *PackageDraft { panic("stub") }

// ReadDraft is the draft of a lip.toml as written. The error is a
// *DraftError when a key that the draft has a field for holds a value of
// another type, or the format is not 4.
func ReadDraft(written *doc.Object) (*PackageDraft, error) { panic("stub") }

// ToJSON is the lip.toml as written with the values of the draft: original,
// when not nil, with the keys of the draft set to its values, and those that
// it leaves empty removed, every other key kept as it is; format is 4.
// original is not changed. Each entry, asset and place keeps the other keys
// of its Source.
func (d *PackageDraft) ToJSON(original *doc.Object) *doc.Object { panic("stub") }

// VariantDraft is a variant: its name, "" for the default variant, and its
// entries.
type VariantDraft struct {
	Name    string
	Entries []*EntryDraft
}

// EntryDraft is an entry of a variant (prot/lip.toml.5.scd, "Keys").
type EntryDraft struct {
	Side          string
	Platform      string
	Dependencies  []*DependencyDraft
	Assets        []*AssetDraft
	Preserve      []string
	Purge         []string
	PreInstall    []string
	PostInstall   []string
	PreUninstall  []string
	PostUninstall []string
	// Source is the entry as it was read, whose other keys ToJSON keeps; nil
	// for a new entry.
	Source *doc.Object
}

// NewEntryDraft is a new entry: for the server on win-x64.
func NewEntryDraft() *EntryDraft { panic("stub") }

// Hook is the commands of a hook, by its index in HookNames; nil for an
// index out of range.
func (e *EntryDraft) Hook(index int) *[]string { panic("stub") }

// DependencyDraft is a dependency: the key, "<package id>" or
// "<package id>#<variant>", and the range.
type DependencyDraft struct {
	Package string
	Range   string
}

// ID is the package id of the key, without its variant: a name without '/'
// stands for a repository of LiteLDev (prot/lip-package.7.scd, "Dependency
// kinds").
func (d *DependencyDraft) ID() string { panic("stub") }

// DependencyVariant is the variant of the key of a dependency: what follows
// its '#', or "".
func DependencyVariant(key string) string { panic("stub") }

// AssetDraft is an asset of an entry.
type AssetDraft struct {
	Type  string
	URLs  []string
	Place []*PlaceDraft
	// Src is the src of an embedded asset (prot/lip.toml.5.scd, "Keys"): the
	// file of the archive of the package that the asset is; "" when the
	// asset has none.
	Src string
	// Source is the asset as it was read; nil for a new one.
	Source *doc.Object
}

// NewAssetDraft is a new asset: of type "self".
func NewAssetDraft() *AssetDraft { panic("stub") }

// PlaceDraft is a member of place: src and dest.
type PlaceDraft struct {
	Src  string
	Dest string
	// Source is the member as it was read; nil for a new one.
	Source *doc.Object
}

// AssetTypes are the types of assets, in the order of prot/lip.toml.5.scd.
var AssetTypes = []string{"self", "zip", "mcmod", "mcpack", "mcaddon", "mcworld"}

// HookNames are the names of the hooks, in the order of prot/lip.toml.5.scd.
var HookNames = []string{"pre_install", "post_install", "pre_uninstall", "post_uninstall"}

// AllowsPlace reports whether an asset of the type may have place: any type
// but "mcmod", "mcpack", "mcaddon" and "mcworld".
func AllowsPlace(assetType string) bool { panic("stub") }

// DraftProblemKind is what is wrong with a value of a draft
// (prot/lip.toml.5.scd); the interface says it in its language.
type DraftProblemKind int

const (
	// ProblemRequired: the value is required and empty.
	ProblemRequired DraftProblemKind = iota
	// ProblemNotModulePath: the package id is not a Go module path; Detail
	// says why.
	ProblemNotModulePath
	// ProblemNotVersion: the version is not a SemVer version.
	ProblemNotVersion
	// ProblemLeadingV: the version starts with "v"; Detail is the version
	// without it.
	ProblemLeadingV
	// ProblemNotHTTPS: the logo does not start with "https://".
	ProblemNotHTTPS
	// ProblemNotVariant: the name of a variant is not "" and does not match
	// ^[a-z0-9_]+(/[a-z0-9_]+)?$.
	ProblemNotVariant
	// ProblemDuplicateVariant: another variant has the same name.
	ProblemDuplicateVariant
	// ProblemNotSide: the side is not "server" or "client".
	ProblemNotSide
	// ProblemNotPlatform: the platform is not a runtime identifier.
	ProblemNotPlatform
	// ProblemOldPlatform: the platform is "server" or "client", the keys of
	// lip before v0.40.
	ProblemOldPlatform
	// ProblemDuplicateEnvironment: another entry of the variant has the same
	// side and platform.
	ProblemDuplicateEnvironment
	// ProblemNotDependencyKey: the key of a dependency is not "<package id>"
	// or "<package id>#<variant>", or names the game
	// (github.com/LiteLDev/minecraft or github.com/LiteLDev/bds) with a
	// variant other than "windows" and "linux"; Detail says why when it can.
	ProblemNotDependencyKey
	// ProblemDuplicateDependency: another dependency of the entry names the
	// same package; github.com/LiteLDev/minecraft and github.com/LiteLDev/bds
	// name the same game.
	ProblemDuplicateDependency
	// ProblemNotModpackRange: the value of a defined fake dependency,
	// "@modpack" or "@library", is not "*".
	ProblemNotModpackRange
	// ProblemNotRange: the range is not a range; Detail is the reason.
	ProblemNotRange
	// ProblemNotAssetType: the type of an asset is not one of AssetTypes.
	ProblemNotAssetType
	// ProblemURLsRequired: an asset of a type other than "self" has no URL.
	ProblemURLsRequired
	// ProblemNotHTTPSURL: a URL does not start with "https://".
	ProblemNotHTTPSURL
	// ProblemPlaceNotAllowed: an asset of a type other than "self" and "zip"
	// has place.
	ProblemPlaceNotAllowed
	// ProblemSecondMcmod: the entry has another asset of type "mcmod".
	ProblemSecondMcmod
	// ProblemNotPath: a src or a dest is not a path; Detail is the rule it
	// breaks.
	ProblemNotPath
	// ProblemNotGlob: a glob is not valid; Detail says why.
	ProblemNotGlob
	// ProblemDestMustBeDirectory: the dest must be "" or end with "/", for a
	// glob or a directory src.
	ProblemDestMustBeDirectory
	// ProblemDestMustBeFile: the dest must name a file, for a file src.
	ProblemDestMustBeFile
	// ProblemNoEntries: the variant has no entry.
	ProblemNoEntries
	// ProblemNoVariants: the package file has no variant.
	ProblemNoVariants
)

// String is the name of the kind, as the C# SDK names it.
func (k DraftProblemKind) String() string { panic("stub") }

// DraftProblem is a problem of a value: its kind, and what the interface
// adds to it, such as the reason of a library, in English, or the value it
// names ("" for none).
type DraftProblem struct {
	Kind   DraftProblemKind
	Detail string
}

// IsTemplate reports whether a text holds a template ("{{" or the start of an
// escape block "{%"), which only the rendered package file can be checked
// for.
func IsTemplate(text string) bool { panic("stub") }

// CheckID checks a package id.
func CheckID(id string) *DraftProblem { panic("stub") }

// CheckVersion checks the version of a package.
func CheckVersion(version string) *DraftProblem { panic("stub") }

// CheckLogo checks the logo of a package.
func CheckLogo(logo string) *DraftProblem { panic("stub") }

// CheckVariantName checks the name of a variant, among the names of every
// variant of the draft.
func CheckVariantName(name string, all []string) *DraftProblem { panic("stub") }

// CheckSide checks the side of an entry.
func CheckSide(side string) *DraftProblem { panic("stub") }

// CheckPlatform checks the platform of an entry, among the entries of its
// variant.
func CheckPlatform(entry *EntryDraft, variant []*EntryDraft) *DraftProblem { panic("stub") }

// CheckDependencyKey checks the key of a dependency, among the dependencies
// of its entry. A fake dependency (a key starting with "@") other than
// "@modpack" and "@library" is ignored, so has no problem but a duplicate.
func CheckDependencyKey(dependency *DependencyDraft, entry []*DependencyDraft) *DraftProblem {
	panic("stub")
}

// CheckDependencyRange checks the range of a dependency: "*" for a defined
// fake dependency ("@modpack" or "@library"), anything for another fake
// dependency, which is ignored, otherwise a range.
func CheckDependencyRange(dependency *DependencyDraft) *DraftProblem { panic("stub") }

// CheckRange checks a version range.
func CheckRange(rng string) *DraftProblem { panic("stub") }

// CheckAssetType checks the type of an asset.
func CheckAssetType(assetType string) *DraftProblem { panic("stub") }

// CheckURLs checks the URLs of an asset as a whole: whether it has one when
// it needs one. An embedded asset, one with a src, needs none.
func CheckURLs(asset *AssetDraft) *DraftProblem { panic("stub") }

// CheckURL checks a URL of an asset.
func CheckURL(url string) *DraftProblem { panic("stub") }

// CheckMcmod checks the type of an asset among the assets of its entry: at
// most one is "mcmod", unless the entry is that of a modpack.
func CheckMcmod(asset *AssetDraft, entry []*AssetDraft, modpack bool) *DraftProblem {
	panic("stub")
}

// CheckPlaceAllowed checks place in an asset of its type.
func CheckPlaceAllowed(asset *AssetDraft) *DraftProblem { panic("stub") }

// CheckSrc checks the src of a member of place (prot/lip.toml.5.scd,
// "Places").
func CheckSrc(place *PlaceDraft) *DraftProblem { panic("stub") }

// CheckDest checks the dest of a member of place, which depends on the form
// of its src.
func CheckDest(place *PlaceDraft) *DraftProblem { panic("stub") }

// CheckGlob checks a glob of preserve or purge (prot/lip.toml.5.scd,
// "Globs"). An empty one is left out.
func CheckGlob(glob string) *DraftProblem { panic("stub") }

// HasProblems reports whether the checks above find a problem in a draft
// that is to be saved.
func HasProblems(d *PackageDraft) bool { panic("stub") }

// RangePreset is a range that the editor offers for a dependency on a
// version that the user chose (prot/lip-package.7.scd, "Terms").
type RangePreset int

const (
	// RangePatch is every version from the one chosen up to the next minor
	// version, as ~ means: ~1.4.2. What the editor recommends.
	RangePatch RangePreset = iota
	// RangeMinor is every version from the one chosen up to the next major
	// version, as ^ means: ^1.4.2.
	RangeMinor
	// RangeAtLeast is the version chosen or any higher one: >=1.4.2.
	RangeAtLeast
	// RangeExact is the version chosen only: 1.4.2.
	RangeExact
	// RangeAny is any version: *.
	RangeAny
)

// RangePresets are the presets in the order the editor offers them, the
// recommended one first.
var RangePresets = []RangePreset{RangePatch, RangeMinor, RangeAtLeast, RangeExact, RangeAny}

// Of is the range of a preset for a version.
func (p RangePreset) Of(version semver.Version) string { panic("stub") }

// String is the name of the preset, as the C# SDK names it.
func (p RangePreset) String() string { panic("stub") }

// MatchRangePreset is the preset that gives a range for a version; ok is
// false when none does.
func MatchRangePreset(rng string, version semver.Version) (preset RangePreset, ok bool) {
	panic("stub")
}

// RangeStart is the version that a range starts at, when it is one that a
// preset gives: what the editor takes as the version chosen for a dependency
// that was read. ok is false when it starts at none.
func RangeStart(rng string) (version semver.Version, ok bool) { panic("stub") }

// PackageLookup is what the editor found out about a package on the network:
// its file of the catalogue (prot/lip-catalog.7.scd, "Files") when the
// catalogue lists it, otherwise the versions it has; or, in Error, why it
// could not find out ("" when it could).
type PackageLookup struct {
	Detail   *catalog.Detail
	Versions []semver.Version
	Error    string
}

// LookupDetail is the lookup of a package that the catalogue lists.
func LookupDetail(detail *catalog.Detail) PackageLookup { panic("stub") }

// LookupVersions is the lookup of a package that the catalogue does not
// list, with its versions.
func LookupVersions(versions []semver.Version) PackageLookup { panic("stub") }

// LookupFailed is the lookup that could not be made, and why.
func LookupFailed(err string) PackageLookup { panic("stub") }

// VersionsOf is the versions of the package that have the variant, from
// highest to lowest.
func (l PackageLookup) VersionsOf(variant string) []semver.Version { panic("stub") }

// RemoteStatus is how a check that reads the network came out.
type RemoteStatus int

const (
	RemoteValid RemoteStatus = iota
	RemoteInvalid
	// RemoteUnknown: the check could not be made, such as when the network
	// cannot be reached.
	RemoteUnknown
)

// RemoteReason is what a check of a dependency found.
type RemoteReason int

const (
	// RemoteNewestInRange: the highest version in the range is Detail.
	RemoteNewestInRange RemoteReason = iota
	// RemoteNoVersionInRange: no version is in the range; Detail is the
	// highest version, when there is one.
	RemoteNoVersionInRange
	// RemoteNotFound: the package has no version: it cannot be found.
	RemoteNotFound
	// RemoteNoVariant: the package has no variant Detail.
	RemoteNoVariant
	// RemoteCannotCheck: the check could not be made; Detail says why.
	RemoteCannotCheck
)

// RemoteCheck is what a check of a dependency that reads the network found.
type RemoteCheck struct {
	Status RemoteStatus
	Reason RemoteReason
	Detail string
}

// CheckDependency is the check of a dependency that reads the network, with
// what was found out about its package: whether the package exists, has its
// variant, and has a version in its range.
func CheckDependency(dependency *DependencyDraft, lookup PackageLookup) RemoteCheck {
	panic("stub")
}

// What is expected when the package of a draft is installed in a workspace
// with a game version and a LeviLamina version, as the catalogue tells: for
// the package itself, and for each of its dependencies. Only the
// dependencies of the package are looked at, not theirs; lip install
// decides.
const (
	// PredictionSide and PredictionPlatform are the side and the platform
	// that the interface installs for (prot/lip.1.scd, "Environment").
	PredictionSide     = SideServer
	PredictionPlatform = "win-x64"
)

// PredictionOutcome is how the installation of a package is expected to go.
type PredictionOutcome int

const (
	PredictInstalls PredictionOutcome = iota
	PredictFails
	// PredictUnknown: what the catalogue says is not enough to tell.
	PredictUnknown
)

// PredictionReason is why the installation of a package is expected to go
// as it does.
type PredictionReason int

const (
	// ReasonHasEntry: the package has an entry for the server on win-x64 in
	// the variant.
	ReasonHasEntry PredictionReason = iota
	// ReasonNoEntry: the package has no entry for the server on win-x64 in
	// the variant.
	ReasonNoEntry
	// ReasonGameInRange: the game version chosen is in the range Detail.
	ReasonGameInRange
	// ReasonGameOutOfRange: the game version chosen is not in the range
	// Detail.
	ReasonGameOutOfRange
	// ReasonLoaderInRange: the LeviLamina version chosen is in the range
	// Detail.
	ReasonLoaderInRange
	// ReasonLoaderOutOfRange: the LeviLamina version chosen is not in the
	// range Detail.
	ReasonLoaderOutOfRange
	// ReasonNoLoader: no LeviLamina is chosen, and the package depends on it.
	ReasonNoLoader
	// ReasonLoaderNotForGame: the LeviLamina version chosen is not for the
	// game version chosen.
	ReasonLoaderNotForGame
	// ReasonWouldInstall: the version Detail would be installed.
	ReasonWouldInstall
	// ReasonNoVersionInRange: no version is in the range.
	ReasonNoVersionInRange
	// ReasonNoVersionFits: no version in the range fits the game and the
	// LeviLamina chosen; Detail is the highest version in the range.
	ReasonNoVersionFits
	// ReasonCompatibilityUnknown: the version Detail is in the range, but the
	// catalogue does not list the package, so whether it fits is not known.
	ReasonCompatibilityUnknown
	// ReasonCannotCheck: what the package is could not be found out; Detail
	// says why.
	ReasonCannotCheck
)

// Prediction is what is expected of a package when it is installed: Package
// names it.
type Prediction struct {
	Package string
	Outcome PredictionOutcome
	Reason  PredictionReason
	Detail  string
}

// PredictEntry is the entry of a variant of the draft that would be
// installed: that for PredictionSide on PredictionPlatform, or nil.
func PredictEntry(draft *PackageDraft, variant string) *EntryDraft { panic("stub") }

// PredictSelf is what is expected of the package of the draft itself, in the
// variant.
func PredictSelf(draft *PackageDraft, variant string) Prediction { panic("stub") }

// PredictDependency is what is expected of a dependency, with what was found
// out about its package (lookup), and about LeviLamina (loaderLookup; lookup
// when nil). loader is nil when no LeviLamina is chosen.
func PredictDependency(dependency *DependencyDraft, game semver.Version, loader *semver.Version,
	lookup PackageLookup, loaderLookup *PackageLookup) Prediction {
	panic("stub")
}

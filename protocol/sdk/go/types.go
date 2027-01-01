// The declarations of the lip SDK for Go. What they do is defined by
// protocol/lip-sdk.3.scd.

package lip

import "encoding/json"

// PackageSpec is a parsed remote repository spec <id>[#<variant>][@<version>].
type PackageSpec struct {
	ID      string  `json:"id"`
	Variant string  `json:"variant"`
	Version *string `json:"version,omitempty"`
}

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

// Format writes the link in canonical form. Returns "" and
// ERR_PKG_INVALID_ARGUMENT if the canonical link is invalid or would not
// preserve the fields.
func (l DeepLink) Format() (string, error) { panic("stub") }

// SemVer is a parsed SemVer 2.0.0 version without a leading "v".
type SemVer struct {
	Major      int64    `json:"major"`
	Minor      int64    `json:"minor"`
	Patch      int64    `json:"patch"`
	Prerelease []string `json:"prerelease"`
	Build      []string `json:"build"`
}

// GameVersion is a build of the game.
type GameVersion struct {
	Build     string  `json:"build"`
	Release   string  `json:"release"`
	Patch     *string `json:"patch,omitempty"`
	BuildHint string  `json:"buildHint"`
	Preview   bool    `json:"preview"`
}

// Satisfies reports whether the game satisfies a game dependency range.
func (g GameVersion) Satisfies(rng string) bool { panic("stub") }

// PackageFile is a parsed package file with templates rendered.
type PackageFile struct {
	Format   int              `json:"format"`
	ID       string           `json:"id"`
	Version  string           `json:"version"`
	Info     *Info            `json:"info,omitempty"`
	Variants []VariantEntries `json:"variants"`
	// contains filtered or unexported fields
}

// Serialize writes the package file as TOML bytes.
func (p *PackageFile) Serialize() ([]byte, error) { panic("stub") }

// SelectEntry selects the entry of variant for side and platform; nil when none
// matches.
func (p *PackageFile) SelectEntry(variant, side, platform string) *Entry { panic("stub") }

// Info is the info table of a package file.
type Info struct {
	Name        *string  `json:"name,omitempty"`
	Description *string  `json:"description,omitempty"`
	Tags        []string `json:"tags"`
	Logo        *string  `json:"logo,omitempty"`
}

// VariantEntries groups the entries of one variant.
type VariantEntries struct {
	Name    string  `json:"name"`
	Entries []Entry `json:"entries"`
}

// Entry is one entry of a variant.
type Entry struct {
	Side     string       `json:"side"`
	Platform string       `json:"platform"`
	Deps     []Dependency `json:"deps"`
	Modpack  bool         `json:"modpack"`
	Assets   []Asset      `json:"assets"`
	Preserve []string     `json:"preserve"`
	Purge    []string     `json:"purge"`
	Hooks    Hooks        `json:"hooks"`
}

// Dependency is a dependency key and version range.
type Dependency struct {
	Key   string `json:"key"`
	Range string `json:"range"`
}

// Asset is an asset of an entry.
type Asset struct {
	Type  string   `json:"type"`
	URLs  []string `json:"urls"`
	Src   *string  `json:"src,omitempty"`
	Place []Place  `json:"place"`
}

// Place is one placement mapping of an asset.
type Place struct {
	Src  string `json:"src"`
	Dest string `json:"dest"`
}

// Hooks holds the hook commands of an entry.
type Hooks struct {
	PreInstall    []string `json:"preInstall"`
	PostInstall   []string `json:"postInstall"`
	PreUninstall  []string `json:"preUninstall"`
	PostUninstall []string `json:"postUninstall"`
}

// StateFile is .lip/state.json.
type StateFile struct {
	Format   int            `json:"format"`
	Side     string         `json:"side"`
	Platform string         `json:"platform"`
	Game     *StateGame     `json:"game,omitempty"`
	Packages []StatePackage `json:"packages"`
}

// StateGame is the game recorded in a state file: BuildHint is "", "windows" or
// "linux".
type StateGame struct {
	Build     string `json:"build"`
	BuildHint string `json:"build_hint,omitempty"`
}

// StatePackage is an installed package in a state file.
type StatePackage struct {
	Manifest       *PackageFile               `json:"manifest"`
	Variant        string                     `json:"variant"`
	Explicit       bool                       `json:"explicit"`
	Ref            string                     `json:"ref"`
	Commit         *string                    `json:"commit,omitempty"`
	Files          []string                   `json:"files"`
	AssetData      map[string]json.RawMessage `json:"asset_data,omitempty"`
	HooksConfirmed *string                    `json:"hooks_confirmed,omitempty"`
	Overrides      []OverriddenFile           `json:"overrides,omitempty"`
}

// OverriddenFile is a file of another installed package overridden by a package.
type OverriddenFile struct {
	Path       string `json:"path"`
	Owner      string `json:"owner"`
	Backup     string `json:"backup"`
	Executable bool   `json:"executable,omitempty"`
}

// InitOptions configures InitPackage.
type InitOptions struct {
	ID string `json:"id"`
}

// Asker asks the user for values needed by MigratePackage and reports migration notes.
type Asker interface {
	AskValid(question string, validate func(answer string) *string) *string
	Note(note string)
}

// OperationOptions configures Install, Update, Uninstall and Setup.
type OperationOptions struct {
	DryRun         bool `json:"dryRun"`
	IgnoreScripts  bool `json:"ignoreScripts"`
	NoDependencies bool `json:"noDependencies"`
}

// PlannedPackage is one planned package or game change: Action is "install",
// "uninstall", "replace" or "mark".
type PlannedPackage struct {
	Identity      string       `json:"identity"`
	Version       string       `json:"version"`
	Action        string       `json:"action"`
	FromToothJSON bool         `json:"fromToothJson"`
	Game          *GameVersion `json:"game,omitempty"`
}

// SetupRequest requests a workspace setup: Build is "", "windows" or "linux".
type SetupRequest struct {
	Game          *string  `json:"game,omitempty"`
	Build         string   `json:"build"`
	Loader        bool     `json:"loader"`
	LoaderVersion *string  `json:"loaderVersion,omitempty"`
	ExtraRequests []string `json:"extraRequests"`
}

// SetupPlan is returned by Lip.PlanSetup: Packages are the planned changes
// and LeftOut are identities of incompatible explicitly-installed kept packages
// that would be uninstalled.
type SetupPlan struct {
	Packages []PlannedPackage `json:"packages"`
	LeftOut  []string         `json:"leftOut"`
}

// InstalledList splits installed packages into explicit and implicit
// "<identity>@<version>" lists.
type InstalledList struct {
	Explicit []string `json:"explicit"`
	Implicit []string `json:"implicit"`
}

// InstalledPackage is an installed package read from the state file.
type InstalledPackage struct {
	Identity    string                     `json:"identity"`
	ID          string                     `json:"id"`
	Variant     string                     `json:"variant"`
	Version     string                     `json:"version"`
	Name        *string                    `json:"name,omitempty"`
	Description *string                    `json:"description,omitempty"`
	Logo        *string                    `json:"logo,omitempty"`
	Tags        []string                   `json:"tags"`
	Explicit    bool                       `json:"explicit"`
	Ref         string                     `json:"ref"`
	Files       []string                   `json:"files"`
	AssetData   map[string]json.RawMessage `json:"assetData,omitempty"`
}

// LocalPackage is a content package read from a local path by Lip.ReadLocal.
type LocalPackage struct {
	ID       string `json:"id"`
	Version  string `json:"version"`
	Name     string `json:"name"`
	Type     string `json:"type"`
	Manifest []byte `json:"manifest"`
	// contains filtered or unexported fields
}

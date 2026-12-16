package packagefile

import (
	"errors"
	"fmt"
	"regexp"
	"slices"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/doc"
	"github.com/LiteLDev/lip/sdk/go/migrate"
	"github.com/LiteLDev/lip/sdk/go/pathglob"
	"github.com/LiteLDev/lip/sdk/go/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/ref"
	"github.com/LiteLDev/lip/sdk/go/semver"
)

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
	// ProblemLeadingV: the version starts with "v", which a version does
	// not; Detail is the version without it.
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
	// ProblemNotDependencyKey: the key of a dependency is not
	// "<package id>" or "<package id>#<variant>", or names the game with a
	// variant it cannot have; Detail says why when it can.
	ProblemNotDependencyKey
	// ProblemDuplicateDependency: another dependency of the entry names the
	// same package.
	ProblemDuplicateDependency
	// ProblemNotVirtualDependency: the key starts with "@" but is not
	// "@modpack", the only fake dependency.
	ProblemNotVirtualDependency
	// ProblemNotModpackRange: the value of "@modpack" is not "*".
	ProblemNotModpackRange
	// ProblemNotRange: the range is not a range; Detail is the reason.
	ProblemNotRange
	// ProblemNotAssetType: the type of an asset is not one of AssetTypes.
	ProblemNotAssetType
	// ProblemURLsRequired: an asset of a type other than "self" has no URL.
	ProblemURLsRequired
	// ProblemNotHTTPSURL: a URL does not start with "https://".
	ProblemNotHTTPSURL
	// ProblemPlaceNotAllowed: an asset of a type other than "self" and
	// "zip" has place.
	ProblemPlaceNotAllowed
	// ProblemSecondMcmod: the entry has another asset of type "mcmod".
	ProblemSecondMcmod
	// ProblemNotPath: a src or a dest is not a path; Detail is the rule it
	// breaks.
	ProblemNotPath
	// ProblemNotGlob: a glob is not valid; Detail says why.
	ProblemNotGlob
	// ProblemDestMustBeDirectory: the dest must be "" or end with "/", for
	// a glob or a directory src.
	ProblemDestMustBeDirectory
	// ProblemDestMustBeFile: the dest must name a file, for a file src.
	ProblemDestMustBeFile
	// ProblemNoEntries: the variant has no entry.
	ProblemNoEntries
	// ProblemNoVariants: the package file has no variant.
	ProblemNoVariants
)

var problemNames = []string{
	"Required", "NotModulePath", "NotVersion", "LeadingV", "NotHttps", "NotVariant",
	"DuplicateVariant", "NotSide", "NotPlatform", "OldPlatform", "DuplicateEnvironment",
	"NotDependencyKey", "DuplicateDependency", "NotVirtualDependency", "NotModpackRange",
	"NotRange", "NotAssetType", "UrlsRequired", "NotHttpsUrl", "PlaceNotAllowed", "SecondMcmod",
	"NotPath", "NotGlob", "DestMustBeDirectory", "DestMustBeFile", "NoEntries", "NoVariants",
}

// String is the name of the kind, as the C# SDK names it.
func (k DraftProblemKind) String() string {
	if int(k) >= 0 && int(k) < len(problemNames) {
		return problemNames[k]
	}
	return fmt.Sprintf("DraftProblemKind(%d)", int(k))
}

// DraftProblem is a problem of a value: its kind, and what the interface
// adds to it, such as the reason of a library, in English, or the value it
// names ("" for none).
type DraftProblem struct {
	Kind   DraftProblemKind
	Detail string
}

func problem(kind DraftProblemKind, detail string) *DraftProblem {
	return &DraftProblem{Kind: kind, Detail: detail}
}

// The checks below are those of the values of a draft that need no network,
// each as prot/lip.toml.5.scd and lip.schema.toml state it: nil when the
// value is valid. A value that holds a template ({{ … }}, or an escape block
// {%{ … }%}) is checked once it is rendered, by CheckDocument.

// IsTemplate reports whether a text holds a template, which only the
// rendered package file can be checked for.
func IsTemplate(text string) bool {
	return strings.Contains(text, "{{") || strings.Contains(text, "{%")
}

// CheckID checks a package id.
func CheckID(id string) *DraftProblem {
	if id == "" {
		return problem(ProblemRequired, "")
	}
	if IsTemplate(id) {
		return nil
	}
	if err := ref.CheckModulePath(id); err != nil {
		var mp *ref.ModulePathError
		if errors.As(err, &mp) {
			return problem(ProblemNotModulePath, mp.Reason)
		}
		return problem(ProblemNotModulePath, err.Error())
	}
	return nil
}

// CheckVersion checks the version of a package.
func CheckVersion(version string) *DraftProblem {
	if version == "" {
		return problem(ProblemRequired, "")
	}
	if IsTemplate(version) {
		return nil
	}
	if _, err := semver.Parse(version); err == nil {
		return nil
	}
	if rest, ok := strings.CutPrefix(version, "v"); ok {
		if _, err := semver.Parse(rest); err == nil {
			return problem(ProblemLeadingV, rest)
		}
	}
	return problem(ProblemNotVersion, "")
}

// CheckLogo checks the logo of a package.
func CheckLogo(logo string) *DraftProblem {
	if logo == "" || IsTemplate(logo) || strings.HasPrefix(logo, "https://") {
		return nil
	}
	return problem(ProblemNotHTTPS, "")
}

// CheckVariantName checks the name of a variant, among the names of every
// variant of the draft.
func CheckVariantName(name string, all []string) *DraftProblem {
	if name != "" && !ref.IsValidVariant(name) {
		return problem(ProblemNotVariant, "")
	}
	n := 0
	for _, other := range all {
		if other == name {
			n++
		}
	}
	if n > 1 {
		return problem(ProblemDuplicateVariant, "")
	}
	return nil
}

func isSide(s string) bool { return s == SideServer || s == SideClient }

// CheckSide checks the side of an entry.
func CheckSide(side string) *DraftProblem {
	if IsTemplate(side) || isSide(side) {
		return nil
	}
	return problem(ProblemNotSide, "")
}

// CheckPlatform checks the platform of an entry, among the entries of its
// variant.
func CheckPlatform(entry *EntryDraft, variant []*EntryDraft) *DraftProblem {
	switch {
	case entry.Platform == "":
		return problem(ProblemRequired, "")
	case IsTemplate(entry.Platform):
		return nil
	case isSide(entry.Platform):
		return problem(ProblemOldPlatform, "")
	case !pkgfile.IsRuntime(entry.Platform):
		return problem(ProblemNotPlatform, "")
	}
	n := 0
	for _, other := range variant {
		if other.Side == entry.Side && other.Platform == entry.Platform {
			n++
		}
	}
	if n > 1 {
		return problem(ProblemDuplicateEnvironment, "")
	}
	return nil
}

// gameKey is the package a key of deps names for finding duplicates: the
// game for a key of github.com/LiteLDev/minecraft or github.com/LiteLDev/bds,
// whatever its build hint; otherwise the key in full, in lowercase ASCII.
func gameKey(key string) string {
	full := pkgmodel.ExpandBare(key)
	path, _, _ := strings.Cut(full, "#")
	if equalFoldASCII(path, pkgmodel.MinecraftID) || equalFoldASCII(path, pkgmodel.BDSID) {
		return "\x00game"
	}
	return strings.ToLower(full)
}

// buildHints are the variants that github.com/LiteLDev/bds may have
// (prot/lip-package.7.scd, "Dependency kinds").
var buildHints = []string{"", "windows", "linux"}

// CheckDependencyKey checks the key of a dependency, among the
// dependencies of its entry.
func CheckDependencyKey(dependency *DependencyDraft, entry []*DependencyDraft) *DraftProblem {
	if dependency.Package == "" {
		return problem(ProblemRequired, "")
	}
	if pkgmodel.IsVirtualDependency(dependency.Package) {
		if dependency.Package != pkgmodel.ModpackKey {
			return problem(ProblemNotVirtualDependency, "")
		}
		n := 0
		for _, other := range entry {
			if other.Package == dependency.Package {
				n++
			}
		}
		if n > 1 {
			return problem(ProblemDuplicateDependency, "")
		}
		return nil
	}

	// A name without '/' stands for a repository of LiteLDev.
	key := pkgmodel.ExpandBare(dependency.Package)
	r, reason, ok := ref.TryParse(key, false)
	if !ok || r.Kind != ref.KindSpec || r.GitRef != nil {
		return problem(ProblemNotDependencyKey, reason)
	}
	path, variant, hasVariant := strings.Cut(key, "#")
	if equalFoldASCII(path, pkgmodel.MinecraftID) && hasVariant {
		return problem(ProblemNotDependencyKey,
			fmt.Sprintf("the game %s has no variant", pkgmodel.MinecraftID))
	}
	if equalFoldASCII(path, pkgmodel.BDSID) && !slices.Contains(buildHints, variant) {
		return problem(ProblemNotDependencyKey,
			fmt.Sprintf("%s has no variant '%s': its build hint is \"windows\" or \"linux\"", pkgmodel.BDSID, variant))
	}
	n := 0
	for _, other := range entry {
		if !pkgmodel.IsVirtualDependency(other.Package) && gameKey(other.Package) == gameKey(key) {
			n++
		}
	}
	if n > 1 {
		return problem(ProblemDuplicateDependency, "")
	}
	return nil
}

// CheckDependencyRange checks the range of a dependency: "*" for the fake
// dependency "@modpack", otherwise a range.
func CheckDependencyRange(dependency *DependencyDraft) *DraftProblem {
	if dependency.Package == pkgmodel.ModpackKey {
		if dependency.Range == pkgmodel.ModpackRange {
			return nil
		}
		return problem(ProblemNotModpackRange, "")
	}
	return CheckRange(dependency.Range)
}

// CheckRange checks a version range.
func CheckRange(rng string) *DraftProblem {
	if rng == "" {
		return problem(ProblemRequired, "")
	}
	if IsTemplate(rng) {
		return nil
	}
	if _, err := semver.ParseVersionRange(rng); err != nil {
		detail := ""
		if inner := errors.Unwrap(err); inner != nil {
			detail = inner.Error()
		}
		return problem(ProblemNotRange, detail)
	}
	return nil
}

// CheckAssetType checks the type of an asset.
func CheckAssetType(assetType string) *DraftProblem {
	if slices.Contains(AssetTypes, assetType) || IsTemplate(assetType) {
		return nil
	}
	return problem(ProblemNotAssetType, "")
}

// CheckURLs checks the URLs of an asset as a whole: whether it has one when
// it needs one. An embedded asset, one with a src, needs none.
func CheckURLs(asset *AssetDraft) *DraftProblem {
	if asset.Type == "self" || !slices.Contains(AssetTypes, asset.Type) {
		return nil
	}
	if slices.ContainsFunc(asset.URLs, func(u string) bool { return u != "" }) {
		return nil
	}
	if asset.Src != "" && asset.Type != "zip" {
		return nil
	}
	return problem(ProblemURLsRequired, "")
}

// CheckURL checks a URL of an asset.
func CheckURL(url string) *DraftProblem {
	if url == "" || IsTemplate(url) || strings.HasPrefix(url, "https://") {
		return nil
	}
	return problem(ProblemNotHTTPSURL, "")
}

// CheckMcmod checks the type of an asset among the assets of its entry: at
// most one is "mcmod", unless the entry is that of a modpack.
func CheckMcmod(asset *AssetDraft, entry []*AssetDraft, modpack bool) *DraftProblem {
	if modpack || asset.Type != "mcmod" {
		return nil
	}
	for _, other := range entry {
		if other == asset {
			break
		}
		if other.Type == "mcmod" {
			return problem(ProblemSecondMcmod, "")
		}
	}
	return nil
}

// CheckPlaceAllowed checks place in an asset of its type.
func CheckPlaceAllowed(asset *AssetDraft) *DraftProblem {
	if !AllowsPlace(asset.Type) && len(asset.Place) > 0 {
		return problem(ProblemPlaceNotAllowed, "")
	}
	return nil
}

// CheckSrc checks the src of a member of place (prot/lip.toml.5.scd,
// "Places").
func CheckSrc(place *PlaceDraft) *DraftProblem {
	if IsTemplate(place.Src) {
		return nil
	}
	if rule := pathRule(place.Src); rule != "" {
		return problem(ProblemNotPath, rule)
	}
	if pathglob.HasMeta(place.Src) {
		if _, err := pathglob.Compile(place.Src); err != nil {
			return problem(ProblemNotGlob, err.Error())
		}
	}
	return nil
}

// CheckDest checks the dest of a member of place, which depends on the form
// of its src.
func CheckDest(place *PlaceDraft) *DraftProblem {
	if IsTemplate(place.Dest) || IsTemplate(place.Src) {
		return nil
	}
	if rule := pathRule(place.Dest); rule != "" {
		return problem(ProblemNotPath, rule)
	}
	directory := place.Dest == "" || strings.HasSuffix(place.Dest, "/")
	directorySrc := pathglob.HasMeta(place.Src) || place.Src == "" || strings.HasSuffix(place.Src, "/")
	switch {
	case directorySrc && !directory:
		return problem(ProblemDestMustBeDirectory, "")
	case !directorySrc && directory:
		return problem(ProblemDestMustBeFile, "")
	}
	return nil
}

// CheckGlob checks a glob of preserve or purge (prot/lip.toml.5.scd,
// "Globs"). An empty one is left out.
func CheckGlob(glob string) *DraftProblem {
	if glob == "" || IsTemplate(glob) {
		return nil
	}
	if _, err := pathglob.Compile(glob); err != nil {
		return problem(ProblemNotGlob, err.Error())
	}
	return nil
}

var driveLetter = regexp.MustCompile(`^[A-Za-z]:`)

// pathRule is the rule of "Places" that a src or a dest breaks, or "".
func pathRule(path string) string {
	switch {
	case strings.HasPrefix(path, "/"):
		return "/…"
	case driveLetter.MatchString(path):
		return "C:"
	case strings.Contains(path, "//"):
		return "//"
	case strings.Contains(path, `\`):
		return `\`
	case slices.Contains(strings.Split(path, "/"), ".."):
		return ".."
	}
	return ""
}

// HasProblems reports whether the checks above find a problem in a draft
// that is to be saved.
func HasProblems(d *PackageDraft) bool {
	if CheckID(d.ID) != nil || CheckVersion(d.Version) != nil || CheckLogo(d.Logo) != nil {
		return true
	}
	if len(d.Variants) == 0 {
		return true
	}
	names := make([]string, len(d.Variants))
	for i, v := range d.Variants {
		names[i] = v.Name
	}
	for _, v := range d.Variants {
		if CheckVariantName(v.Name, names) != nil || len(v.Entries) == 0 {
			return true
		}
		for _, e := range v.Entries {
			if CheckSide(e.Side) != nil || CheckPlatform(e, v.Entries) != nil {
				return true
			}
			for _, dep := range e.Dependencies {
				if CheckDependencyKey(dep, e.Dependencies) != nil || CheckDependencyRange(dep) != nil {
					return true
				}
			}
			for _, g := range append(slices.Clone(e.Preserve), e.Purge...) {
				if CheckGlob(g) != nil {
					return true
				}
			}
			modpack := slices.ContainsFunc(e.Dependencies, func(d *DependencyDraft) bool {
				return d.Package == pkgmodel.ModpackKey
			})
			for _, a := range e.Assets {
				if CheckAssetType(a.Type) != nil || CheckURLs(a) != nil ||
					CheckMcmod(a, e.Assets, modpack) != nil || CheckPlaceAllowed(a) != nil {
					return true
				}
				for _, u := range a.URLs {
					if CheckURL(u) != nil {
						return true
					}
				}
				for _, p := range a.Place {
					if CheckSrc(p) != nil || CheckDest(p) != nil {
						return true
					}
				}
			}
		}
	}
	return false
}

// CheckDocument is why the package file as written is not valid, with its
// templates rendered, as lip says it; "" when it is valid.
func CheckDocument(written *doc.Object) string {
	rendered, err := migrate.RenderDocument(written)
	if err != nil {
		return "The " + FileName + " has a template that cannot be rendered: " + err.Error()
	}
	if _, err := pkgfile.Parse(rendered); err != nil {
		var fe *pkgfile.FormatError
		if errors.As(err, &fe) && strings.HasSuffix(fe.Message, ":") && fe.Err != nil {
			return fe.Message + " " + fe.Err.Error()
		}
		return err.Error()
	}
	return ""
}

func equalFoldASCII(a, b string) bool {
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

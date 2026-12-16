package modpack

import (
	"archive/zip"
	"bufio"
	"os"
	"path/filepath"
	"sort"
	"strconv"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/doc"
	"github.com/LiteLDev/lip/sdk/go/install"
	"github.com/LiteLDev/lip/sdk/go/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/ref"
)

// LeviLaminaID is the package id of the loader, an optional dependency of an
// exported modpack.
const LeviLaminaID = "github.com/LiteLDev/LeviLamina"

// Kind is what an item of a plan is: the kinds of lip-sdk(3), "modpack".
type Kind string

const (
	// KindMod is a mod folder that no package installed, or a mod imported
	// as its content package.
	KindMod Kind = "mod"
	// KindBehaviorPack, KindResourcePack and KindSkinPack are packs that no
	// package installed, or that were imported as their content package (an
	// add-on is the kind of its first pack: a behavior pack, else a resource
	// pack).
	KindBehaviorPack Kind = "behaviorPack"
	KindResourcePack Kind = "resourcePack"
	KindSkinPack     Kind = "skinPack"
	// KindWorld is a world that no package installed, or that was imported
	// as its content package.
	KindWorld Kind = "world"
	// KindConfig is the configuration files of a mod of a package.
	KindConfig Kind = "config"
	// KindFile is the files of a package installed from a local file.
	KindFile Kind = "file"
)

// Item is one thing an export can put into the archive.
type Item struct {
	// ID identifies the item in a selection, e.g. "world:My World".
	ID   string `json:"id"`
	Kind Kind   `json:"kind"`
	// Name is the name to show: the package id, world or pack name, or mod
	// folder.
	Name string `json:"name"`
	// Detail is the version of a pack, mod or package, or the folder of a
	// world.
	Detail string `json:"detail,omitempty"`
	// Size is the size in bytes of the files put into the archive.
	Size int64 `json:"size"`
	// Files are the workspace-relative files put into the archive, for
	// KindConfig and KindFile.
	Files []string `json:"files,omitempty"`
	// Required is true for an item that cannot be left out; no item is
	// (only a Dependency may be).
	Required bool `json:"required"`

	// Owner is, for configuration, the ID of the Dependency of the package
	// whose mod it configures; leaving that dependency out leaves it out.
	Owner string `json:"owner,omitempty"`

	dir   string             // the source folder of a world, pack or mod
	asset pkgmodel.AssetType // the asset type it is exported as; "" for KindConfig and KindFile
	// archive and src are, for a content package of levimc.internal, its
	// archive in the instance (.lip/local/<sha256>) and the path in it of
	// its embedded asset, which the export embeds as it is (unless dir is
	// set: a world is exported as it is now).
	archive, src string
}

// Dependency is a package installed from outside the instance, which the
// export depends on at its installed version instead of putting it into the
// archive.
type Dependency struct {
	// ID identifies the dependency in a selection: "dependency:<Identity>".
	ID string `json:"id"`
	// Identity is the dependency key: the package id, then '#' and the
	// variant when not "".
	Identity string `json:"identity"`
	// Name is the name to show.
	Name string `json:"name"`
	// Version is the installed version, the exact version depended on.
	Version string `json:"version"`
	// Required is true for a dependency that cannot be left out: LeviLamina.
	Required bool `json:"required"`
}

// Plan is what exporting an instance shares. Every export is a modpack
// (the fake dependency "@modpack") whose game dependency is
// github.com/LiteLDev/minecraft (pkgmodel.MinecraftID) at the game version
// of the instance, with LeviLamina when the instance has it.
type Plan struct {
	Dependencies []Dependency `json:"dependencies"`
	Items        []Item       `json:"items"`
	// Game is the version of the game dependency, the game version of the
	// instance as a SemVer version (Source.Game).
	Game string `json:"game"`
	// GameBuildHint is the variant of the game dependency (Source.GameBuildHint).
	GameBuildHint string `json:"gameBuildHint,omitempty"`
	// LeviLamina is the version of LeviLamina the pack depends on, "" when
	// the instance has none.
	LeviLamina string `json:"leviLamina,omitempty"`
}

// Source is the instance an export reads.
type Source struct {
	// InstanceDir is the instance folder, the package workspace.
	InstanceDir string
	// Lock is the package state of the instance; nil when it has none.
	Lock *pkgmodel.LockFile
	// Platform is the platform of the exported entry, e.g. "win-x64".
	Platform string
	// Game is the range of the game dependency of the export: the patch of
	// the game of the instance, or its release when it has no patch
	// (prot/lip-package.7.scd, "Game versions"); an export without one fails
	// with ErrNoGameVersion.
	Game string
	// GameBuildHint is the build of the game of the instance: "" for a client
	// instance, "windows" or "linux" for a server workspace; any other value
	// fails the export with ErrInvalidMeta. A client instance exports an entry
	// of the side "client" that depends on github.com/LiteLDev/minecraft; a
	// server workspace one of the side "server", with the worlds of its
	// worlds/ (WorldsDir is then not read), that depends on
	// github.com/LiteLDev/minecraft, or github.com/LiteLDev/minecraft#linux
	// when GameBuildHint is "linux" (prot/lip-pkg.1.scd, "lip pkg export").
	GameBuildHint string
	// BehaviorPacks, ResourcePacks and SkinPacks are the shared pack
	// folders; WorldsDir is the worlds folder of the exported player. A
	// folder that is "" is not exported.
	BehaviorPacks, ResourcePacks, SkinPacks, WorldsDir string
}

// side is the side of the exported entry.
func (s Source) side() string {
	if s.GameBuildHint != "" {
		return pkgmodel.SideServer
	}
	return pkgmodel.SideClient
}

// worldsDir is the folder of the exported worlds.
func (s Source) worldsDir() string {
	if s.GameBuildHint != "" {
		return filepath.Join(s.InstanceDir, "worlds")
	}
	return s.WorldsDir
}

// BuildPlan reads what exporting the instance shares. Mods, packs, add-ons
// and worlds, whether no package installed them or they are content
// packages of levimc.internal (imported by hand), are embedded as assets of
// their type ("mcmod", "mcpack", "mcaddon", "mcworld"): never dependencies,
// never files under files/.
func BuildPlan(src Source) (*Plan, error) {
	if err := checkBuildHint(src.GameBuildHint); err != nil {
		return nil, err
	}
	plan := &Plan{Game: src.Game, GameBuildHint: src.GameBuildHint}
	remoteFiles := map[string]bool{} // folded files of remote packages
	ownedWorlds := map[string]bool{} // folded world folders of packages
	localFiles := map[string]bool{}  // folded files of local packages
	var locals, contents []*pkgmodel.LockedPackage
	remotes := map[string]*pkgmodel.LockedPackage{} // by folded id
	fileOwner := map[string]string{}                // folded file -> identity of its remote package
	var packages []pkgmodel.LockedPackage
	if src.Lock != nil {
		packages = src.Lock.Packages
	}
	for i := range packages {
		p := &packages[i]
		for _, w := range p.Worlds {
			ownedWorlds[fold(strings.TrimSuffix(w, "/"))] = true
		}
		if isContent(p) || isLocal(p) {
			if isContent(p) {
				contents = append(contents, p)
			} else {
				locals = append(locals, p)
			}
			for _, f := range p.Files {
				localFiles[fold(f)] = true
			}
			continue
		}
		remotes[fold(lockedID(p))] = p
		for _, f := range p.Files {
			remoteFiles[fold(f)] = true
			fileOwner[fold(f)] = install.LockedIdentity(p)
		}
	}

	// Dependencies: every explicit remote package, and the remote packages a
	// local package depends on, each at its installed version.
	pinned := map[string]bool{}
	pin := func(p *pkgmodel.LockedPackage) {
		identity := install.LockedIdentity(p)
		if pinned[fold(identity)] {
			return
		}
		pinned[fold(identity)] = true
		version := install.LockedVersion(p)
		loader := strings.EqualFold(lockedID(p), LeviLaminaID)
		plan.Dependencies = append(plan.Dependencies, Dependency{
			ID: "dependency:" + identity, Identity: identity, Name: displayIdentity(identity), Version: version,
			Required: loader,
		})
		if loader {
			plan.LeviLamina = version
		}
	}
	for i := range packages {
		if p := &packages[i]; p.Explicit && !isLocal(p) && !isContent(p) {
			pin(p)
		}
	}
	for _, p := range locals {
		for _, d := range localDeps(p, src.side(), src.Platform) {
			id := d
			if k := strings.IndexByte(id, '#'); k >= 0 {
				id = id[:k]
			}
			if r, ok := remotes[fold(id)]; ok {
				pin(r)
			}
		}
	}
	// LeviLamina is a dependency even when only a mod needed it.
	if r, ok := remotes[fold(LeviLaminaID)]; ok {
		pin(r)
	}
	sort.SliceStable(plan.Dependencies, func(i, j int) bool {
		return depOrder(plan.Dependencies[i].Identity) < depOrder(plan.Dependencies[j].Identity)
	})

	// key is a folder as the state file records the files below it:
	// relative to the instance, or else by its absolute path (a pack folder
	// shared by instances).
	key := func(abs string) string {
		r, err := filepath.Rel(src.InstanceDir, abs)
		if err != nil || r == ".." || strings.HasPrefix(r, ".."+string(filepath.Separator)) || filepath.IsAbs(r) {
			return filepath.ToSlash(abs)
		}
		return filepath.ToSlash(r)
	}
	ownedDir := func(set map[string]bool, relDir string) bool {
		if relDir == "" {
			return false
		}
		prefix := fold(relDir) + "/"
		for f := range set {
			if strings.HasPrefix(f, prefix) {
				return true
			}
		}
		return false
	}

	// Mods: a folder of a package has its configuration exported; a folder
	// no package installed is exported whole, as an asset of type "mcmod".
	modsDir := filepath.Join(src.InstanceDir, "mods")
	for _, folder := range subdirs(modsDir) {
		dir := filepath.Join(modsDir, folder)
		relDir := "mods/" + folder
		if ownedDir(remoteFiles, relDir) || ownedDir(localFiles, relDir) {
			configs := ModConfigFiles(dir)
			if len(configs) == 0 {
				continue
			}
			item := Item{ID: "config:" + folder, Kind: KindConfig, Name: folder}
			prefix := fold(relDir) + "/"
			for f, owner := range fileOwner {
				if strings.HasPrefix(f, prefix) && pinned[fold(owner)] {
					item.Owner = "dependency:" + owner
					break
				}
			}
			for _, c := range configs {
				item.Files = append(item.Files, relDir+"/"+c)
				item.Size += fileSize(filepath.Join(dir, filepath.FromSlash(c)))
			}
			plan.Items = append(plan.Items, item)
			continue
		}
		if !isFile(filepath.Join(dir, "manifest.json")) {
			continue // a disabled mod, or no mod
		}
		plan.Items = append(plan.Items, Item{
			ID: "mod:" + folder, Kind: KindMod, Name: folder, Detail: modVersion(dir),
			Size: dirSize(dir), dir: dir, asset: pkgmodel.AssetMcmod,
		})
	}

	// Content packages: their own content, as the asset they were made of.
	for _, p := range contents {
		if item, ok := contentItem(p, src, key); ok {
			plan.Items = append(plan.Items, item)
		}
	}

	// Local packages: their files, but not configuration (above).
	for _, p := range locals {
		identity := install.LockedIdentity(p)
		item := Item{ID: "file:" + identity, Kind: KindFile, Name: displayIdentity(identity),
			Detail: install.LockedVersion(p)}
		for _, f := range p.Files {
			if IsConfigPath(f) || strings.HasPrefix(f, pkgmodel.MetaDir+"/") || filepath.IsAbs(filepath.FromSlash(f)) {
				continue
			}
			size := fileSize(filepath.Join(src.InstanceDir, filepath.FromSlash(f)))
			if size < 0 {
				continue // gone
			}
			item.Files = append(item.Files, f)
			item.Size += size
		}
		if len(item.Files) > 0 {
			plan.Items = append(plan.Items, item)
		}
	}

	// Packs and worlds that no package installed.
	for _, packs := range []struct {
		dir  string
		kind Kind
	}{{src.BehaviorPacks, KindBehaviorPack}, {src.ResourcePacks, KindResourcePack}, {src.SkinPacks, KindSkinPack}} {
		if packs.dir == "" {
			continue
		}
		for _, folder := range subdirs(packs.dir) {
			dir := filepath.Join(packs.dir, folder)
			r := key(dir)
			if ownedDir(remoteFiles, r) || ownedDir(localFiles, r) || !isFile(filepath.Join(dir, "manifest.json")) {
				continue
			}
			name, version := packHeader(dir)
			if name == "" {
				name = folder
			}
			plan.Items = append(plan.Items, Item{
				ID: string(packs.kind) + ":" + folder, Kind: packs.kind, Name: name, Detail: version,
				Size: dirSize(dir), dir: dir, asset: pkgmodel.AssetMcpack,
			})
		}
	}
	if worldsDir := src.worldsDir(); worldsDir != "" {
		for _, folder := range subdirs(worldsDir) {
			dir := filepath.Join(worldsDir, folder)
			if ownedWorlds[fold(key(dir))] || !isFile(filepath.Join(dir, "level.dat")) {
				continue
			}
			name := levelName(dir)
			if name == "" {
				name = folder
			}
			plan.Items = append(plan.Items, Item{
				ID: "world:" + folder, Kind: KindWorld, Name: name, Detail: folder,
				Size: dirSize(dir), dir: dir, asset: pkgmodel.AssetMcworld,
			})
		}
	}
	return plan, nil
}

// contentItem is the item of a content package of levimc.internal: its
// embedded asset, from the archive the instance keeps; a world as it is now
// when it is still there.
func contentItem(p *pkgmodel.LockedPackage, src Source, key func(string) string) (Item, bool) {
	identity := install.LockedIdentity(p)
	typ := pkgmodel.ContentType(lockedID(p))
	parsed, err := pkgfile.Parse(p.Manifest)
	if err != nil {
		return Item{}, false
	}
	item := Item{ID: "package:" + identity, Name: pkgmodel.DisplayID(identity), Detail: install.LockedVersion(p),
		asset: typ}
	if parsed.Info != nil && strings.TrimSpace(parsed.Info.Name) != "" {
		item.Name = strings.TrimSpace(parsed.Info.Name)
	}
	if source, _, ok := ref.TryParse(p.Ref, true); ok && source.Kind == ref.KindFile {
		if local, err := source.LocalPath(); err == nil && isFile(local) {
			item.archive = local
		}
	}
	if entry := parsed.SelectEntry(p.Variant, src.side(), src.Platform); entry != nil {
		for _, a := range entry.Assets {
			if a.Type == typ && a.Embedded() {
				item.src = a.Src
				break
			}
		}
	}
	switch typ {
	case pkgmodel.AssetMcmod:
		item.Kind = KindMod
	case pkgmodel.AssetMcaddon:
		item.Kind = addonKindOf(p.Files, src, key)
	case pkgmodel.AssetMcworld:
		item.Kind = KindWorld
		for _, w := range p.Worlds {
			dir := filepath.FromSlash(w)
			if !filepath.IsAbs(dir) {
				dir = filepath.Join(src.InstanceDir, dir)
			}
			if isFile(filepath.Join(dir, "level.dat")) {
				item.dir = dir
				item.Size = dirSize(dir)
				break
			}
		}
	default:
		item.Kind = packKindOf(p.Files, src, key)
	}
	if item.dir == "" {
		if item.archive == "" || item.src == "" {
			return Item{}, false
		}
		item.Size = embeddedSize(item.archive, item.src)
	}
	return item, true
}

// packKindOf is the kind of a pack by the folders its files are in.
func packKindOf(files []string, src Source, key func(string) string) Kind {
	for _, k := range []struct {
		dir  string
		kind Kind
	}{{src.BehaviorPacks, KindBehaviorPack}, {src.ResourcePacks, KindResourcePack}, {src.SkinPacks, KindSkinPack}} {
		if k.dir == "" {
			continue
		}
		prefix := fold(key(k.dir)) + "/"
		for _, f := range files {
			if strings.HasPrefix(fold(f), prefix) {
				return k.kind
			}
		}
	}
	return KindResourcePack
}

// addonKindOf is the kind of an add-on by the folders its files are in: a
// behavior pack when it placed one, else a resource pack.
func addonKindOf(files []string, src Source, key func(string) string) Kind {
	if src.BehaviorPacks != "" {
		prefix := fold(key(src.BehaviorPacks)) + "/"
		for _, f := range files {
			if strings.HasPrefix(fold(f), prefix) {
				return KindBehaviorPack
			}
		}
	}
	return KindResourcePack
}

// embeddedSize is the size of the file src of the archive at path.
func embeddedSize(path, src string) int64 {
	zr, err := zip.OpenReader(path)
	if err != nil {
		return 0
	}
	defer zr.Close()
	for _, f := range zr.File {
		if f.Name == src {
			return int64(f.UncompressedSize64)
		}
	}
	return 0
}

// depOrder puts LeviLamina first among the dependencies.
func depOrder(name string) int {
	if strings.EqualFold(strings.SplitN(name, "#", 2)[0], LeviLaminaID) {
		return 0
	}
	return 1
}

func isLocal(p *pkgmodel.LockedPackage) bool {
	return strings.HasPrefix(strings.ToLower(p.Ref), "file:")
}

// isContent reports whether a package is a content package of
// levimc.internal, which is never a dependency of an export.
func isContent(p *pkgmodel.LockedPackage) bool {
	return pkgmodel.ContentType(lockedID(p)) != ""
}

func lockedID(p *pkgmodel.LockedPackage) string {
	return strings.SplitN(install.LockedIdentity(p), "#", 2)[0]
}

// localDeps are the dependency keys of the client entry of a local package.
func localDeps(p *pkgmodel.LockedPackage, side, platform string) []string {
	parsed, err := pkgfile.Parse(p.Manifest)
	if err != nil {
		return nil
	}
	entry := parsed.SelectEntry(p.Variant, side, platform)
	if entry == nil {
		return nil
	}
	keys := make([]string, 0, len(entry.Deps))
	for _, d := range entry.Deps {
		// A fake dependency ("@modpack", "@library", any other "@" key) names
		// no package.
		if !pkgmodel.IsInternalID(d.Key) && !strings.HasPrefix(d.Key, "@") {
			keys = append(keys, d.Key)
		}
	}
	return keys
}

func fold(s string) string { return strings.ToLower(s) }

func subdirs(dir string) []string {
	entries, err := os.ReadDir(dir)
	if err != nil {
		return nil
	}
	var out []string
	for _, e := range entries {
		if e.IsDir() {
			out = append(out, e.Name())
		}
	}
	sort.Strings(out)
	return out
}

func isFile(p string) bool {
	info, err := os.Stat(p)
	return err == nil && info.Mode().IsRegular()
}

// fileSize is the size of a regular file, or -1 when there is none.
func fileSize(p string) int64 {
	info, err := os.Stat(p)
	if err != nil || !info.Mode().IsRegular() {
		return -1
	}
	return info.Size()
}

func dirSize(dir string) int64 {
	var total int64
	_ = filepath.Walk(dir, func(_ string, info os.FileInfo, err error) error {
		if err == nil && info.Mode().IsRegular() {
			total += info.Size()
		}
		return nil
	})
	return total
}

// levelName is the first line of the levelname.txt of a world.
func levelName(dir string) string {
	f, err := os.Open(filepath.Join(dir, "levelname.txt"))
	if err != nil {
		return ""
	}
	defer f.Close()
	line, _ := bufio.NewReader(f).ReadString('\n')
	return strings.TrimSpace(strings.TrimPrefix(line, "\uFEFF"))
}

// packHeader is the header.name and header.version of the manifest.json of a
// pack.
func packHeader(dir string) (name, version string) {
	obj := readLenientObject(filepath.Join(dir, "manifest.json"))
	header, _ := memberObject(obj, "header")
	name, _ = memberString(header, "name")
	return name, versionText(header)
}

// modVersion is the "version" of the manifest.json of a mod.
func modVersion(dir string) string {
	v, _ := memberString(readLenientObject(filepath.Join(dir, "manifest.json")), "version")
	return v
}

func readLenientObject(p string) *doc.Object {
	b, err := os.ReadFile(p)
	if err != nil {
		return nil
	}
	v, err := install.ParseLenientJSON(b)
	if err != nil {
		return nil
	}
	obj, _ := v.(*doc.Object)
	return obj
}

func memberObject(obj *doc.Object, key string) (*doc.Object, bool) {
	if obj == nil {
		return nil, false
	}
	v, ok := obj.Get(key)
	if !ok {
		return nil, false
	}
	o, ok := v.(*doc.Object)
	return o, ok
}

func memberString(obj *doc.Object, key string) (string, bool) {
	if obj == nil {
		return "", false
	}
	v, ok := obj.Get(key)
	if !ok {
		return "", false
	}
	s, ok := v.(string)
	return s, ok
}

// versionText is header.version, a string or an array of numbers, as text.
func versionText(header *doc.Object) string {
	if header == nil {
		return ""
	}
	v, ok := header.Get("version")
	if !ok {
		return ""
	}
	switch t := v.(type) {
	case string:
		return t
	case []any:
		parts := make([]string, 0, len(t))
		for _, n := range t {
			if i, ok := doc.IntegerMember(n); ok {
				parts = append(parts, strconv.FormatInt(i, 10))
			}
		}
		return strings.Join(parts, ".")
	}
	return ""
}

// displayIdentity is an identity as the launcher shows it (as
// catalog.DisplayIdentity, which this package cannot import): without the
// domain levimc.internal (pkgmodel.DisplayID), a tooth.json's
// legacy client variant as the variant the catalogue folds it into,
// "<id>#client" as "<id>", "<id>#client_<y>" as "<id>#<y>". The dependency
// key written keeps the identity.
func displayIdentity(identity string) string {
	identity = pkgmodel.DisplayID(identity)
	id, variant, found := strings.Cut(identity, "#")
	switch {
	case !found:
		return identity
	case variant == "client":
		return id
	case strings.HasPrefix(variant, "client_") && len(variant) > len("client_"):
		return id + "#" + strings.TrimPrefix(variant, "client_")
	}
	return identity
}

package modpack

import (
	"archive/zip"
	"bufio"
	"context"
	"os"
	"path/filepath"
	"sort"
	"strconv"
	"strings"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/install"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
	"github.com/LiteLDev/lip/sdk/go/packagefile"
	"github.com/LiteLDev/lip/sdk/go/versions"
)

const leviLaminaID = "github.com/LiteLDev/LeviLamina"

// Kind identifies what a ModpackItem represents (prot/lip-sdk.3.scd,
// "modpack").
type Kind string

const (
	KindDependency   Kind = "dependency"
	KindMod          Kind = "mod"
	KindBehaviorPack Kind = "behaviorPack"
	KindResourcePack Kind = "resourcePack"
	KindSkinPack     Kind = "skinPack"
	KindWorld        Kind = "world"
	KindConfig       Kind = "config"
	KindFile         Kind = "file"
)

// PlanOptions overrides the Bedrock content directories scanned by Plan
// (prot/lip-sdk.3.scd, "modpack"). Empty fields fall back to workspace defaults.
type PlanOptions struct {
	BehaviorPacks string `json:"behaviorPacks,omitempty"`
	ResourcePacks string `json:"resourcePacks,omitempty"`
	SkinPacks     string `json:"skinPacks,omitempty"`
	Worlds        string `json:"worlds,omitempty"`
}

// ModpackItem is one exportable item in a ModpackPlan.
type ModpackItem struct {
	ID       string   `json:"id"`
	Kind     Kind     `json:"kind"`
	Name     string   `json:"name"`
	Detail   *string  `json:"detail,omitempty"`
	Size     int64    `json:"size"`
	Files    []string `json:"files"`
	Required bool     `json:"required"`
	Owner    *string  `json:"owner,omitempty"`
}

// ModpackMeta holds metadata written into an exported modpack's lip.toml.
type ModpackMeta struct {
	ID          string `json:"id"`
	Version     string `json:"version"`
	Name        string `json:"name"`
	Description string `json:"description"`
}

type plannedDep struct {
	id       string
	identity string
	name     string
	version  string
	required bool
}

type itemMeta struct {
	dir     string
	asset   pkgmodel.AssetType
	archive string
	src     string
}

// ModpackPlan is the export plan returned by Plan.
type ModpackPlan struct {
	Items  []ModpackItem        `json:"items"`
	Game   versions.GameVersion `json:"game"`
	Loader *string              `json:"loader,omitempty"`

	deps      []plannedDep
	meta      map[string]itemMeta
	side      string
	platform  string
	buildHint string
	gameRange string
}

func optStr(s string) *string {
	if s == "" {
		return nil
	}
	cp := s
	return &cp
}

func checkCtx(ctx context.Context) error {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return &lip.Error{Code: lip.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	return nil
}

// Plan computes what exporting workspace with state and game shares as a
// modpack, optionally overriding Bedrock content directories via options.
func Plan(ctx context.Context, workspace string, state packagefile.StateFile, game versions.GameVersion, options *PlanOptions) (*ModpackPlan, error) {
	if err := checkCtx(ctx); err != nil {
		return nil, err
	}
	buildHint := game.BuildHint
	if buildHint == "" && state.Game != nil {
		buildHint = state.Game.BuildHint
	}
	if err := checkBuildHint(buildHint); err != nil {
		return nil, err
	}
	side := state.Side
	if side == "" {
		if buildHint != "" {
			side = pkgmodel.SideServer
		} else {
			side = pkgmodel.SideClient
		}
	}
	platform := state.Platform
	if platform == "" {
		platform = "win-x64"
	}
	gameRange := ""
	if game.Patch != nil && strings.TrimSpace(*game.Patch) != "" {
		gameRange = strings.TrimSpace(*game.Patch)
	} else if strings.TrimSpace(game.Release) != "" {
		gameRange = strings.TrimSpace(game.Release)
	} else if parsed, ok := versions.ParseGame(game.Build); ok {
		if parsed.Patch != nil && *parsed.Patch != "" {
			gameRange = *parsed.Patch
		} else {
			gameRange = parsed.Release
		}
	}
	if gameRange == "" {
		return nil, &lip.Error{Code: lip.CodeInvalidArgument, Message: "the game version of the workspace is unknown"}
	}

	plan := &ModpackPlan{
		Items:     []ModpackItem{},
		Game:      game,
		meta:      map[string]itemMeta{},
		side:      side,
		platform:  platform,
		buildHint: buildHint,
		gameRange: gameRange,
	}

	behaviorPacks := filepath.Join(workspace, "behavior_packs")
	resourcePacks := filepath.Join(workspace, "resource_packs")
	skinPacks := filepath.Join(workspace, "skin_packs")
	worldsDir := filepath.Join(workspace, "worlds")
	if options != nil {
		if strings.TrimSpace(options.BehaviorPacks) != "" {
			behaviorPacks = options.BehaviorPacks
		}
		if strings.TrimSpace(options.ResourcePacks) != "" {
			resourcePacks = options.ResourcePacks
		}
		if strings.TrimSpace(options.SkinPacks) != "" {
			skinPacks = options.SkinPacks
		}
		if strings.TrimSpace(options.Worlds) != "" {
			worldsDir = options.Worlds
		}
	}

	remoteFiles := map[string]bool{}
	localFiles := map[string]bool{}
	var locals, contents []*packagefile.StatePackage
	remotes := map[string]*packagefile.StatePackage{}
	fileOwner := map[string]string{}

	pkgIdentity := func(p *packagefile.StatePackage) string {
		if p.Manifest == nil {
			return ""
		}
		return ref.Identity(p.Manifest.ID, p.Variant)
	}
	pkgID := func(p *packagefile.StatePackage) string {
		if p.Manifest == nil {
			return ""
		}
		return p.Manifest.ID
	}
	pkgVersion := func(p *packagefile.StatePackage) string {
		if p.Manifest == nil {
			return ""
		}
		return p.Manifest.Version
	}

	for i := range state.Packages {
		p := &state.Packages[i]
		id := pkgID(p)
		if pkgmodel.ContentType(id) != "" || strings.HasPrefix(strings.ToLower(p.Ref), "file:") {
			if pkgmodel.ContentType(id) != "" {
				contents = append(contents, p)
			} else {
				locals = append(locals, p)
			}
			for _, f := range p.Files {
				localFiles[fold(f)] = true
			}
			continue
		}
		remotes[fold(id)] = p
		identity := pkgIdentity(p)
		for _, f := range p.Files {
			remoteFiles[fold(f)] = true
			fileOwner[fold(f)] = identity
		}
	}

	pinned := map[string]bool{}
	pin := func(p *packagefile.StatePackage) {
		identity := pkgIdentity(p)
		if identity == "" || pinned[fold(identity)] {
			return
		}
		pinned[fold(identity)] = true
		version := pkgVersion(p)
		loader := strings.EqualFold(pkgID(p), leviLaminaID)
		plan.deps = append(plan.deps, plannedDep{
			id:       "dependency:" + identity,
			identity: identity,
			name:     displayIdentity(identity),
			version:  version,
			required: loader,
		})
		if loader {
			v := version
			plan.Loader = &v
		}
	}
	for i := range state.Packages {
		p := &state.Packages[i]
		id := pkgID(p)
		if p.Explicit && pkgmodel.ContentType(id) == "" && !strings.HasPrefix(strings.ToLower(p.Ref), "file:") {
			pin(p)
		}
	}
	for _, p := range locals {
		if p.Manifest == nil {
			continue
		}
		entry := p.Manifest.SelectEntry(p.Variant, side, platform)
		if entry == nil {
			continue
		}
		for _, d := range entry.Deps {
			if pkgmodel.IsInternalID(d.Key) || strings.HasPrefix(d.Key, "@") {
				continue
			}
			id := strings.SplitN(d.Key, "#", 2)[0]
			if r, ok := remotes[fold(id)]; ok {
				pin(r)
			}
		}
	}
	if r, ok := remotes[fold(leviLaminaID)]; ok {
		pin(r)
	}
	sort.SliceStable(plan.deps, func(i, j int) bool {
		return depOrder(plan.deps[i].identity) < depOrder(plan.deps[j].identity)
	})
	for _, d := range plan.deps {
		plan.Items = append(plan.Items, ModpackItem{
			ID:       d.id,
			Kind:     KindDependency,
			Name:     d.name,
			Detail:   optStr(d.version),
			Files:    []string{},
			Required: d.required,
		})
	}

	relKey := func(abs string) string {
		r, err := filepath.Rel(workspace, abs)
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

	// Mods
	modsDir := filepath.Join(workspace, "mods")
	for _, folder := range subdirs(modsDir) {
		dir := filepath.Join(modsDir, folder)
		relDir := "mods/" + folder
		if ownedDir(remoteFiles, relDir) || ownedDir(localFiles, relDir) {
			configs := modConfigFiles(dir)
			if len(configs) == 0 {
				continue
			}
			item := ModpackItem{ID: "config:" + folder, Kind: KindConfig, Name: folder, Files: []string{}}
			prefix := fold(relDir) + "/"
			for f, owner := range fileOwner {
				if strings.HasPrefix(f, prefix) && pinned[fold(owner)] {
					item.Owner = optStr("dependency:" + owner)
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
			continue
		}
		id := "mod:" + folder
		plan.Items = append(plan.Items, ModpackItem{
			ID:     id,
			Kind:   KindMod,
			Name:   folder,
			Detail: optStr(modVersion(dir)),
			Size:   dirSize(dir),
			Files:  []string{},
		})
		plan.meta[id] = itemMeta{dir: dir, asset: pkgmodel.AssetMcmod}
	}

	// Content packages
	for _, p := range contents {
		if item, meta, ok := contentItem(p, workspace, side, platform, behaviorPacks, resourcePacks, skinPacks, relKey); ok {
			plan.Items = append(plan.Items, item)
			plan.meta[item.ID] = meta
		}
	}

	// Local packages
	for _, p := range locals {
		identity := pkgIdentity(p)
		item := ModpackItem{
			ID:     "file:" + identity,
			Kind:   KindFile,
			Name:   displayIdentity(identity),
			Detail: optStr(pkgVersion(p)),
			Files:  []string{},
		}
		for _, f := range p.Files {
			if isConfigPath(f) || strings.HasPrefix(f, pkgmodel.MetaDir+"/") || filepath.IsAbs(filepath.FromSlash(f)) {
				continue
			}
			size := fileSize(filepath.Join(workspace, filepath.FromSlash(f)))
			if size < 0 {
				continue
			}
			item.Files = append(item.Files, f)
			item.Size += size
		}
		if len(item.Files) > 0 {
			plan.Items = append(plan.Items, item)
		}
	}

	// Unowned packs
	for _, packs := range []struct {
		dir  string
		kind Kind
	}{{behaviorPacks, KindBehaviorPack}, {resourcePacks, KindResourcePack}, {skinPacks, KindSkinPack}} {
		for _, folder := range subdirs(packs.dir) {
			dir := filepath.Join(packs.dir, folder)
			r := relKey(dir)
			if ownedDir(remoteFiles, r) || ownedDir(localFiles, r) || !isFile(filepath.Join(dir, "manifest.json")) {
				continue
			}
			name, version := packHeader(dir)
			if name == "" {
				name = folder
			}
			id := string(packs.kind) + ":" + folder
			plan.Items = append(plan.Items, ModpackItem{
				ID:     id,
				Kind:   packs.kind,
				Name:   name,
				Detail: optStr(version),
				Size:   dirSize(dir),
				Files:  []string{},
			})
			plan.meta[id] = itemMeta{dir: dir, asset: pkgmodel.AssetMcpack}
		}
	}

	// Unowned worlds
	for _, folder := range subdirs(worldsDir) {
		dir := filepath.Join(worldsDir, folder)
		r := relKey(dir)
		if ownedDir(remoteFiles, r) || ownedDir(localFiles, r) || !isFile(filepath.Join(dir, "level.dat")) {
			continue
		}
		name := levelName(dir)
		if name == "" {
			name = folder
		}
		id := "world:" + folder
		plan.Items = append(plan.Items, ModpackItem{
			ID:     id,
			Kind:   KindWorld,
			Name:   name,
			Detail: optStr(folder),
			Size:   dirSize(dir),
			Files:  []string{},
		})
		plan.meta[id] = itemMeta{dir: dir, asset: pkgmodel.AssetMcworld}
	}

	return plan, nil
}

func contentItem(p *packagefile.StatePackage, workspace, side, platform, bp, rp, sp string, relKey func(string) string) (ModpackItem, itemMeta, bool) {
	if p.Manifest == nil {
		return ModpackItem{}, itemMeta{}, false
	}
	identity := ref.Identity(p.Manifest.ID, p.Variant)
	typ := pkgmodel.ContentType(p.Manifest.ID)
	name := pkgmodel.DisplayID(identity)
	if p.Manifest.Info != nil && p.Manifest.Info.Name != nil && strings.TrimSpace(*p.Manifest.Info.Name) != "" {
		name = strings.TrimSpace(*p.Manifest.Info.Name)
	}
	item := ModpackItem{
		ID:     "package:" + identity,
		Name:   name,
		Detail: optStr(p.Manifest.Version),
		Files:  []string{},
	}
	meta := itemMeta{asset: typ}
	if source, _, ok := ref.TryParse(p.Ref, true); ok && source.Kind == ref.KindFile {
		if local, err := source.LocalPath(); err == nil && isFile(local) {
			meta.archive = local
		}
	}
	if entry := p.Manifest.SelectEntry(p.Variant, side, platform); entry != nil {
		for _, a := range entry.Assets {
			if pkgmodel.AssetType(a.Type) == typ && a.Src != nil && *a.Src != "" {
				meta.src = *a.Src
				break
			}
		}
	}
	switch typ {
	case pkgmodel.AssetMcmod:
		item.Kind = KindMod
	case pkgmodel.AssetMcaddon:
		item.Kind = addonKindOf(p.Files, bp, relKey)
	case pkgmodel.AssetMcworld:
		item.Kind = KindWorld
	default:
		item.Kind = packKindOf(p.Files, bp, rp, sp, relKey)
	}
	if meta.dir == "" {
		if meta.archive == "" || meta.src == "" {
			return ModpackItem{}, itemMeta{}, false
		}
		item.Size = embeddedSize(meta.archive, meta.src)
	}
	return item, meta, true
}

func packKindOf(files []string, bp, rp, sp string, relKey func(string) string) Kind {
	for _, k := range []struct {
		dir  string
		kind Kind
	}{{bp, KindBehaviorPack}, {rp, KindResourcePack}, {sp, KindSkinPack}} {
		if k.dir == "" {
			continue
		}
		prefix := fold(relKey(k.dir)) + "/"
		for _, f := range files {
			if strings.HasPrefix(fold(f), prefix) {
				return k.kind
			}
		}
	}
	return KindResourcePack
}

func addonKindOf(files []string, bp string, relKey func(string) string) Kind {
	if bp != "" {
		prefix := fold(relKey(bp)) + "/"
		for _, f := range files {
			if strings.HasPrefix(fold(f), prefix) {
				return KindBehaviorPack
			}
		}
	}
	return KindResourcePack
}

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

func depOrder(name string) int {
	if strings.EqualFold(strings.SplitN(name, "#", 2)[0], leviLaminaID) {
		return 0
	}
	return 1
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

func levelName(dir string) string {
	f, err := os.Open(filepath.Join(dir, "levelname.txt"))
	if err != nil {
		return ""
	}
	defer f.Close()
	line, _ := bufio.NewReader(f).ReadString('\n')
	return strings.TrimSpace(strings.TrimPrefix(line, "\uFEFF"))
}

func packHeader(dir string) (name, version string) {
	obj := readLenientObject(filepath.Join(dir, "manifest.json"))
	header, _ := memberObject(obj, "header")
	name, _ = memberString(header, "name")
	return name, versionText(header)
}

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

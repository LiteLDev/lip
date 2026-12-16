package modpack

import (
	"archive/zip"
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"os"
	"path/filepath"
	"regexp"
	"strconv"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/doc"
	"github.com/LiteLDev/lip/sdk/go/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
)

// The layout of an exported archive, the one lip writes: lip.toml at its
// root; worlds, packs, add-ons and mods as .mcworld, .mcpack, .mcaddon and
// .mcmod files under content/mcworld/, content/mcpack/, content/mcaddon/ and
// content/mcmod/, each an asset of its type whose src names it; the
// configuration of mods under config/mcmod/<mod>/<path>, placed into mods/
// and listed in preserve; and the files of local packages under files/ at
// their workspace-relative path. One "self" asset places config/mcmod/ and
// files/.
const (
	worldsPrefix = "content/mcworld/"
	packsPrefix  = "content/mcpack/"
	addonsPrefix = "content/mcaddon/"
	modsPrefix   = "content/mcmod/"
	configPrefix = "config/mcmod/"
	filesPrefix  = "files/"
)

// configArchivePath is where the configuration file rel
// (mods/<mod>/<path>) goes in the archive: config/mcmod/<mod>/<path>.
func configArchivePath(rel string) string {
	return configPrefix + strings.TrimPrefix(rel, "mods/")
}

// Meta is what the exported package file says about the pack.
type Meta struct {
	ID          string `json:"id"`
	Version     string `json:"version"`
	Name        string `json:"name"`
	Description string `json:"description"`
}

// ErrInvalidMeta is returned, wrapped, when the meta makes no valid package
// file (e.g. an id that is not a Go module path).
var ErrInvalidMeta = errors.New("invalid modpack metadata")

// ErrNoGameVersion is returned when the plan has no game version for the
// game dependency (Source.Game).
var ErrNoGameVersion = errors.New("the game version of the instance is unknown")

// entry is an item chosen for export with the archive path it writes.
type entry struct {
	item    Item
	archive string // the .mcworld, .mcpack, .mcaddon or .mcmod, for an item with an asset
}

// assetPrefixes are the directories of the archive of the asset types.
var assetPrefixes = map[pkgmodel.AssetType]string{
	pkgmodel.AssetMcworld: worldsPrefix, pkgmodel.AssetMcpack: packsPrefix,
	pkgmodel.AssetMcaddon: addonsPrefix, pkgmodel.AssetMcmod: modsPrefix,
}

// Chosen are the items that an export that leaves out the ids excluded (of
// items and dependencies) puts into the archive: those not excluded, and
// configuration only with its owner. A required item always is.
func (p *Plan) Chosen(excluded []string) []Item {
	out := []Item{}
	for _, e := range p.chosen(excluded) {
		out = append(out, e.item)
	}
	return out
}

// ChosenDependencies are the dependencies that an export that leaves out
// the ids excluded depends on: those not excluded, and the required ones.
func (p *Plan) ChosenDependencies(excluded []string) []Dependency {
	ex := set(excluded)
	out := []Dependency{}
	for _, d := range p.Dependencies {
		if d.Required || !ex[d.ID] {
			out = append(out, d)
		}
	}
	return out
}

// Size is the size in bytes of the files that an export that leaves out the
// ids excluded puts into the archive (Chosen), lip.toml left out.
func (p *Plan) Size(excluded []string) int64 {
	var n int64
	for _, it := range p.Chosen(excluded) {
		n += it.Size
	}
	return n
}

func set(ids []string) map[string]bool {
	out := map[string]bool{}
	for _, id := range ids {
		out[id] = true
	}
	return out
}

func (p *Plan) chosen(excluded []string) []entry {
	ex := set(excluded)
	for _, d := range p.Dependencies {
		if d.Required {
			delete(ex, d.ID) // a required dependency is never left out, nor its configuration
		}
	}
	var out []entry
	used := map[string]bool{}
	unique := func(prefix, base, ext string) string {
		name := safeName(base)
		candidate := prefix + name + ext
		for n := 2; used[strings.ToLower(candidate)]; n++ {
			candidate = fmt.Sprintf("%s%s (%d)%s", prefix, name, n, ext)
		}
		used[strings.ToLower(candidate)] = true
		return candidate
	}
	for _, it := range p.Items {
		if !it.Required && (ex[it.ID] || it.Owner != "" && ex[it.Owner]) {
			continue
		}
		e := entry{item: it}
		if prefix, ok := assetPrefixes[it.asset]; ok {
			base := filepath.Base(it.dir)
			if it.dir == "" || it.asset == pkgmodel.AssetMcworld {
				base = it.Name
			}
			e.archive = unique(prefix, base, "."+string(it.asset))
		}
		out = append(out, e)
	}
	return out
}

// Manifest is the lip.toml of the export of the plan.
// excluded are the ids of the items and dependencies to leave out.
func (p *Plan) Manifest(excluded []string, meta Meta, platform string) ([]byte, error) {
	return manifest(p.chosen(excluded), p.ChosenDependencies(excluded), meta, platform, p.Game, p.GameBuildHint)
}

// manifest is the lip.toml of a modpack: one entry, of the side "server"
// when buildHint is not "" and "client" otherwise, that depends on
// "@modpack", on github.com/LiteLDev/minecraft (#linux for the build hint
// "linux") at the game version game (the game dependency) and on the chosen
// dependencies.
func manifest(chosen []entry, dependencies []Dependency, meta Meta, platform, game, buildHint string) ([]byte, error) {
	if strings.TrimSpace(game) == "" {
		return nil, ErrNoGameVersion
	}
	if err := checkBuildHint(buildHint); err != nil {
		return nil, err
	}
	// prot/lip-pkg.1.scd, "lip pkg export": the variant #linux only for the
	// build hint "linux"; a Windows server depends on plain minecraft.
	gameKey := pkgmodel.MinecraftID
	if buildHint == "linux" {
		gameKey += "#linux"
	}
	deps := doc.NewObject()
	deps.Set(pkgmodel.ModpackKey, pkgmodel.ModpackRange)
	deps.Set(gameKey, strings.TrimSpace(game))
	var assets []any
	var preserve []any
	for _, d := range dependencies {
		deps.Set(d.Identity, d.Version)
	}
	hasConfigs, hasFiles := false, false
	for _, e := range chosen {
		if e.archive != "" {
			assets = append(assets, typedAsset(string(e.item.asset), e.archive))
			continue
		}
		switch e.item.Kind {
		case KindConfig:
			hasConfigs = true
			for _, f := range e.item.Files {
				preserve = append(preserve, escapeGlob(f))
			}
		case KindFile:
			hasFiles = true
		}
	}
	if hasConfigs || hasFiles {
		var places []any
		addPlace := func(src, dest string) {
			place := doc.NewObject()
			place.Set("src", src)
			place.Set("dest", dest)
			places = append(places, place)
		}
		if hasConfigs {
			addPlace(configPrefix, "mods/")
		}
		if hasFiles {
			addPlace(filesPrefix, "")
		}
		self := doc.NewObject()
		self.Set("type", "self")
		self.Set("place", places)
		assets = append(assets, self)
	}

	e := doc.NewObject()
	side := pkgmodel.SideClient
	if buildHint != "" {
		side = pkgmodel.SideServer
	}
	e.Set("side", side)
	e.Set("platform", platform)
	e.Set("deps", deps)
	if len(assets) > 0 {
		e.Set("assets", assets)
	}
	if len(preserve) > 0 {
		e.Set("preserve", preserve)
	}
	variants := doc.NewObject()
	variants.Set("", []any{e})

	root := doc.NewObject()
	root.Set(pkgmodel.FormatKey, json.Number(strconv.Itoa(pkgmodel.Format)))
	root.Set("id", strings.TrimSpace(meta.ID))
	root.Set("version", strings.TrimSpace(meta.Version))
	info := doc.NewObject()
	if name := strings.TrimSpace(meta.Name); name != "" {
		info.Set("name", name)
	}
	if desc := strings.TrimSpace(meta.Description); desc != "" {
		info.Set("description", desc)
	}
	if info.Len() > 0 {
		root.Set("info", info)
	}
	root.Set("variants", variants)
	escapeTemplates(root)

	data, err := doc.MarshalTOML(root)
	if err != nil {
		return nil, err
	}
	if _, err := pkgfile.ParseTOML(data); err != nil {
		return nil, fmt.Errorf("%w: %v", ErrInvalidMeta, err)
	}
	return data, nil
}

// checkBuildHint fails with ErrInvalidMeta for a build of the game that is
// not "", "windows" or "linux" (prot/lip-package.7.scd, "Dependency kinds").
func checkBuildHint(hint string) error {
	switch hint {
	case "", "windows", "linux":
		return nil
	}
	return fmt.Errorf("%w: the build of the game '%s' is not \"\", \"windows\" or \"linux\"", ErrInvalidMeta, hint)
}

func typedAsset(typ, src string) *doc.Object {
	a := doc.NewObject()
	a.Set("type", typ)
	a.Set("src", src)
	return a
}

// escapeTemplates makes every string of the package file stand for itself:
// strings are Scriban templates (lip.toml(5)), in which "{{" opens code.
func escapeTemplates(v any) any {
	switch t := v.(type) {
	case string:
		return strings.ReplaceAll(t, "{{", `{{"{{"}}`)
	case *doc.Object:
		for _, k := range t.Keys() {
			val, _ := t.Get(k)
			t.Set(k, escapeTemplates(val))
		}
		return t
	case []any:
		for i := range t {
			t[i] = escapeTemplates(t[i])
		}
		return t
	}
	return v
}

// escapeGlob makes a path a glob that matches only itself.
func escapeGlob(p string) string {
	return globMeta.ReplaceAllString(p, `[$0]`)
}

var globMeta = regexp.MustCompile(`[*?\[\]]`)

var unsafeName = regexp.MustCompile(`[<>:"/\\|?*\x00-\x1f]`)

// safeName is a file name for a world or pack: its name without characters
// that file names cannot hold.
func safeName(name string) string {
	s := strings.TrimSpace(unsafeName.ReplaceAllString(name, "_"))
	s = strings.Trim(s, ". ")
	if s == "" {
		return "untitled"
	}
	return s
}

// Progress is told the bytes written of the total.
type Progress func(done, total int64)

// Write writes the export of the plan as a ZIP archive to out.
// excluded are the ids of the items and dependencies to leave out.
func (p *Plan) Write(ctx context.Context, src Source, excluded []string, meta Meta, out io.Writer, progress Progress) error {
	chosen := p.chosen(excluded)
	data, err := manifest(chosen, p.ChosenDependencies(excluded), meta, src.Platform, p.Game, p.GameBuildHint)
	if err != nil {
		return err
	}
	var total int64
	for _, e := range chosen {
		total += e.item.Size
	}
	w := &progressWriter{ctx: ctx, total: total, progress: progress}

	zw := zip.NewWriter(out)
	f, err := zw.Create(pkgmodel.PackageFileName)
	if err != nil {
		return err
	}
	if _, err := f.Write(data); err != nil {
		return err
	}
	written := map[string]bool{}
	for _, e := range chosen {
		switch {
		case e.archive != "":
			// The inner archive is compressed; store it as it is.
			inner, err := zw.CreateHeader(&zip.FileHeader{Name: e.archive, Method: zip.Store})
			if err != nil {
				return err
			}
			if e.item.dir == "" {
				// A content package: the asset it was made of.
				err = copyEmbedded(e.item.archive, e.item.src, inner, w)
			} else {
				err = zipDir(e.item.dir, inner, w)
			}
			if err != nil {
				return err
			}
		default:
			for _, rel := range e.item.Files {
				abs := filepath.Join(src.InstanceDir, filepath.FromSlash(rel))
				name := filesPrefix + rel
				if e.item.Kind == KindConfig {
					name = configArchivePath(rel)
				}
				if err := addFile(zw, name, abs, w, written); err != nil {
					return err
				}
			}
		}
	}
	return zw.Close()
}

func addFile(zw *zip.Writer, name, abs string, w *progressWriter, written map[string]bool) error {
	if written[strings.ToLower(name)] {
		return nil
	}
	written[strings.ToLower(name)] = true
	in, err := os.Open(abs)
	if err != nil {
		return err
	}
	defer in.Close()
	out, err := zw.CreateHeader(&zip.FileHeader{Name: name, Method: zip.Deflate})
	if err != nil {
		return err
	}
	_, err = io.Copy(out, w.tee(in))
	return err
}

// copyEmbedded copies the file src of the ZIP archive at path to out.
func copyEmbedded(path, src string, out io.Writer, w *progressWriter) error {
	zr, err := zip.OpenReader(path)
	if err != nil {
		return err
	}
	defer zr.Close()
	for _, f := range zr.File {
		if f.Name != src {
			continue
		}
		in, err := f.Open()
		if err != nil {
			return err
		}
		defer in.Close()
		_, err = io.Copy(out, w.tee(in))
		return err
	}
	return fmt.Errorf("%s has no file %s", path, src)
}

// zipDir writes the files of dir as a ZIP archive to out.
func zipDir(dir string, out io.Writer, w *progressWriter) error {
	zw := zip.NewWriter(out)
	err := walkFiles(dir, func(abs, rel string) error {
		in, err := os.Open(abs)
		if err != nil {
			return err
		}
		defer in.Close()
		f, err := zw.CreateHeader(&zip.FileHeader{Name: rel, Method: zip.Deflate})
		if err != nil {
			return err
		}
		_, err = io.Copy(f, w.tee(in))
		return err
	})
	if err != nil {
		return err
	}
	return zw.Close()
}

// walkFiles calls fn for every regular file below dir, with its path
// relative to dir, '/'-separated.
func walkFiles(dir string, fn func(abs, rel string) error) error {
	return filepath.Walk(dir, func(p string, info os.FileInfo, err error) error {
		if err != nil {
			return err
		}
		if !info.Mode().IsRegular() {
			return nil
		}
		rel, err := filepath.Rel(dir, p)
		if err != nil {
			return err
		}
		return fn(p, filepath.ToSlash(rel))
	})
}

type progressWriter struct {
	ctx      context.Context
	done     int64
	total    int64
	progress Progress
}

func (w *progressWriter) tee(r io.Reader) io.Reader { return &countingReader{r: r, w: w} }

type countingReader struct {
	r io.Reader
	w *progressWriter
}

func (c *countingReader) Read(p []byte) (int, error) {
	if err := c.w.ctx.Err(); err != nil {
		return 0, err
	}
	n, err := c.r.Read(p)
	if n > 0 {
		c.w.done += int64(n)
		if c.w.progress != nil {
			c.w.progress(c.w.done, c.w.total)
		}
	}
	return n, err
}

package modpack

import (
	"archive/zip"
	"context"
	"encoding/json"
	"fmt"
	"io"
	"os"
	"path/filepath"
	"regexp"
	"strconv"
	"strings"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
)

const (
	worldsPrefix = "content/mcworld/"
	packsPrefix  = "content/mcpack/"
	addonsPrefix = "content/mcaddon/"
	modsPrefix   = "content/mcmod/"
	configPrefix = "config/mcmod/"
	filesPrefix  = "files/"
)

func configArchivePath(rel string) string {
	return configPrefix + strings.TrimPrefix(rel, "mods/")
}

type exportEntry struct {
	item    ModpackItem
	meta    itemMeta
	archive string
}

var assetPrefixes = map[pkgmodel.AssetType]string{
	pkgmodel.AssetMcworld: worldsPrefix,
	pkgmodel.AssetMcpack:  packsPrefix,
	pkgmodel.AssetMcaddon: addonsPrefix,
	pkgmodel.AssetMcmod:   modsPrefix,
}

func setOf(ids []string) map[string]bool {
	out := map[string]bool{}
	for _, id := range ids {
		out[id] = true
	}
	return out
}

func (p *ModpackPlan) chosenDeps(excluded []string) []plannedDep {
	ex := setOf(excluded)
	out := []plannedDep{}
	for _, d := range p.deps {
		if d.required || !ex[d.id] {
			out = append(out, d)
		}
	}
	return out
}

func (p *ModpackPlan) chosenEntries(excluded []string) []exportEntry {
	ex := setOf(excluded)
	for _, d := range p.deps {
		if d.required {
			delete(ex, d.id)
		}
	}
	var out []exportEntry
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
		if it.Kind == KindDependency {
			continue
		}
		owner := ""
		if it.Owner != nil {
			owner = *it.Owner
		}
		if !it.Required && (ex[it.ID] || (owner != "" && ex[owner])) {
			continue
		}
		m := p.meta[it.ID]
		e := exportEntry{item: it, meta: m}
		if prefix, ok := assetPrefixes[m.asset]; ok {
			base := filepath.Base(m.dir)
			if m.dir == "" || m.asset == pkgmodel.AssetMcworld {
				base = it.Name
			}
			e.archive = unique(prefix, base, "."+string(m.asset))
		}
		out = append(out, e)
	}
	return out
}

// Manifest generates the lip.toml bytes of the modpack with excluded item ids
// omitted.
func (p *ModpackPlan) Manifest(excluded []string, meta ModpackMeta, platform string) ([]byte, error) {
	if p == nil {
		return nil, &lip.Error{Code: lip.CodeInvalidArgument, Message: "modpack plan is nil"}
	}
	if platform == "" {
		platform = p.platform
	}
	return buildManifest(p.chosenEntries(excluded), p.chosenDeps(excluded), meta, p.side, platform, p.gameRange, p.buildHint)
}

func buildManifest(chosen []exportEntry, dependencies []plannedDep, meta ModpackMeta, side, platform, game, buildHint string) ([]byte, error) {
	if strings.TrimSpace(game) == "" {
		return nil, &lip.Error{Code: lip.CodeInvalidArgument, Message: "the game version of the instance is unknown"}
	}
	if err := checkBuildHint(buildHint); err != nil {
		return nil, err
	}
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
		deps.Set(d.identity, d.version)
	}
	hasConfigs, hasFiles := false, false
	for _, e := range chosen {
		if e.archive != "" {
			assets = append(assets, typedAsset(string(e.meta.asset), e.archive))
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
	if side == "" {
		if buildHint != "" {
			side = pkgmodel.SideServer
		} else {
			side = pkgmodel.SideClient
		}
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
		return nil, &lip.Error{Code: lip.CodeInvalidPackage, Message: err.Error(), Err: err}
	}
	if _, err := pkgfile.ParseTOML(data); err != nil {
		return nil, &lip.Error{Code: lip.CodeInvalidArgument, Message: fmt.Sprintf("invalid modpack metadata: %v", err), Err: err}
	}
	return data, nil
}

func checkBuildHint(hint string) error {
	switch hint {
	case "", "windows", "linux":
		return nil
	}
	return &lip.Error{
		Code:    lip.CodeInvalidArgument,
		Message: fmt.Sprintf("the build of the game '%s' is not \"\", \"windows\" or \"linux\"", hint),
	}
}

func typedAsset(typ, src string) *doc.Object {
	a := doc.NewObject()
	a.Set("type", typ)
	a.Set("src", src)
	return a
}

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

func escapeGlob(p string) string { return globMeta.ReplaceAllString(p, `[$0]`) }

var globMeta = regexp.MustCompile(`[*?\[\]]`)
var unsafeName = regexp.MustCompile(`[<>:"/\\|?*\x00-\x1f]`)

func safeName(name string) string {
	s := strings.TrimSpace(unsafeName.ReplaceAllString(name, "_"))
	s = strings.Trim(s, ". ")
	if s == "" {
		return "untitled"
	}
	return s
}

// Write writes the modpack archive for workspace to output, omitting excluded
// item ids and reporting byte progress to reporter when non-nil.
func (p *ModpackPlan) Write(ctx context.Context, workspace string, excluded []string, meta ModpackMeta, output string, reporter host.Reporter) error {
	if err := checkCtx(ctx); err != nil {
		return err
	}
	if p == nil {
		return &lip.Error{Code: lip.CodeInvalidArgument, Message: "modpack plan is nil"}
	}
	chosen := p.chosenEntries(excluded)
	data, err := buildManifest(chosen, p.chosenDeps(excluded), meta, p.side, p.platform, p.gameRange, p.buildHint)
	if err != nil {
		return err
	}
	if err := os.MkdirAll(filepath.Dir(output), 0o755); err != nil {
		return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	tmp := output + ".tmp"
	f, err := os.Create(tmp)
	if err != nil {
		return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	var total int64 = int64(len(data))
	for _, e := range chosen {
		if e.item.Size > 0 {
			total += e.item.Size
		}
	}
	prog := newExportProgress(reporter, total)
	writeErr := writeArchive(ctx, workspace, chosen, data, f, prog)
	closeErr := f.Close()
	if writeErr != nil {
		prog.finish()
		_ = os.Remove(tmp)
		return writeErr
	}
	if closeErr != nil {
		prog.finish()
		_ = os.Remove(tmp)
		return &lip.Error{Code: lip.CodeOperationFailed, Message: closeErr.Error(), Err: closeErr}
	}
	if err := os.Rename(tmp, output); err != nil {
		prog.finish()
		_ = os.Remove(tmp)
		return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	prog.finish()
	return nil
}

type exportProgress struct {
	rep   host.Reporter
	done  int64
	total int64
}

func newExportProgress(rep host.Reporter, total int64) *exportProgress {
	p := &exportProgress{rep: rep, total: total}
	if rep != nil {
		rep.Progress(host.Progress{
			ID:      "modpack_export",
			Stage:   host.StageTask,
			Unit:    host.UnitBytes,
			Current: 0,
			Total:   total,
		})
	}
	return p
}

func (p *exportProgress) add(n int64) {
	if p == nil || p.rep == nil || n <= 0 {
		return
	}
	p.done += n
	if p.total > 0 && p.done > p.total {
		p.total = p.done
	}
	p.rep.Progress(host.Progress{
		ID:      "modpack_export",
		Stage:   host.StageTask,
		Unit:    host.UnitBytes,
		Current: p.done,
		Total:   p.total,
	})
}

func (p *exportProgress) finish() {
	if p == nil || p.rep == nil {
		return
	}
	p.rep.Progress(host.Progress{
		ID:      "modpack_export",
		Stage:   host.StageTask,
		Unit:    host.UnitBytes,
		Current: p.done,
		Total:   p.total,
		Done:    true,
	})
}

func writeArchive(ctx context.Context, workspace string, chosen []exportEntry, manifestData []byte, out io.Writer, prog *exportProgress) error {
	zw := zip.NewWriter(out)
	mf, err := zw.Create(pkgmodel.PackageFileName)
	if err != nil {
		return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	if _, err := mf.Write(manifestData); err != nil {
		return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	prog.add(int64(len(manifestData)))
	written := map[string]bool{}
	for _, e := range chosen {
		if err := checkCtx(ctx); err != nil {
			return err
		}
		switch {
		case e.archive != "":
			inner, err := zw.CreateHeader(&zip.FileHeader{Name: e.archive, Method: zip.Store})
			if err != nil {
				return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
			}
			if e.meta.dir == "" {
				err = copyEmbedded(ctx, e.meta.archive, e.meta.src, inner, prog)
			} else {
				err = zipDir(ctx, e.meta.dir, inner, prog)
			}
			if err != nil {
				return err
			}
		default:
			for _, rel := range e.item.Files {
				abs := filepath.Join(workspace, filepath.FromSlash(rel))
				name := filesPrefix + rel
				if e.item.Kind == KindConfig {
					name = configArchivePath(rel)
				}
				if err := addFile(ctx, zw, name, abs, written, prog); err != nil {
					return err
				}
			}
		}
	}
	if err := zw.Close(); err != nil {
		return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	return nil
}

func addFile(ctx context.Context, zw *zip.Writer, name, abs string, written map[string]bool, prog *exportProgress) error {
	if written[strings.ToLower(name)] {
		return nil
	}
	written[strings.ToLower(name)] = true
	if err := checkCtx(ctx); err != nil {
		return err
	}
	in, err := os.Open(abs)
	if err != nil {
		return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	defer in.Close()
	out, err := zw.CreateHeader(&zip.FileHeader{Name: name, Method: zip.Deflate})
	if err != nil {
		return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	if _, err := io.Copy(out, &ctxReader{ctx: ctx, r: in, prog: prog}); err != nil {
		if ctx != nil && ctx.Err() != nil {
			return &lip.Error{Code: lip.CodeTaskCancelled, Message: ctx.Err().Error(), Err: ctx.Err()}
		}
		return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	return nil
}

func copyEmbedded(ctx context.Context, path, src string, out io.Writer, prog *exportProgress) error {
	zr, err := zip.OpenReader(path)
	if err != nil {
		return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	defer zr.Close()
	for _, f := range zr.File {
		if f.Name != src {
			continue
		}
		in, err := f.Open()
		if err != nil {
			return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
		}
		defer in.Close()
		if _, err := io.Copy(out, &ctxReader{ctx: ctx, r: in, prog: prog}); err != nil {
			if ctx != nil && ctx.Err() != nil {
				return &lip.Error{Code: lip.CodeTaskCancelled, Message: ctx.Err().Error(), Err: ctx.Err()}
			}
			return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
		}
		return nil
	}
	return &lip.Error{Code: lip.CodeNotFound, Message: fmt.Sprintf("%s has no file %s", path, src)}
}

func zipDir(ctx context.Context, dir string, out io.Writer, prog *exportProgress) error {
	zw := zip.NewWriter(out)
	err := walkFiles(dir, func(abs, rel string) error {
		if err := checkCtx(ctx); err != nil {
			return err
		}
		in, err := os.Open(abs)
		if err != nil {
			return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
		}
		defer in.Close()
		f, err := zw.CreateHeader(&zip.FileHeader{Name: rel, Method: zip.Deflate})
		if err != nil {
			return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
		}
		if _, err := io.Copy(f, &ctxReader{ctx: ctx, r: in, prog: prog}); err != nil {
			if ctx != nil && ctx.Err() != nil {
				return &lip.Error{Code: lip.CodeTaskCancelled, Message: ctx.Err().Error(), Err: ctx.Err()}
			}
			return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
		}
		return nil
	})
	if err != nil {
		return err
	}
	if err := zw.Close(); err != nil {
		return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	return nil
}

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

type ctxReader struct {
	ctx  context.Context
	r    io.Reader
	prog *exportProgress
}

func (c *ctxReader) Read(p []byte) (int, error) {
	if c.ctx != nil {
		if err := c.ctx.Err(); err != nil {
			return 0, err
		}
	}
	n, err := c.r.Read(p)
	if n > 0 {
		c.prog.add(int64(n))
	}
	return n, err
}

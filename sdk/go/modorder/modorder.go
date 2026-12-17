// Package modorder computes, writes and reads the mod load order of an
// instance (prot/lip-sdk.3.scd, "modorder"; prot/lip-modorder.5.scd).
package modorder

import (
	"bytes"
	"context"
	"errors"
	"math"
	"os"
	"path/filepath"
	"slices"
	"sort"
	"strings"

	json "github.com/goccy/go-json"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/internal/graph"
	"github.com/LiteLDev/lip/sdk/go/internal/install"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
)

const (
	orderFileName                = ".load_order.json"
	orderFormatVersion           = 1
	legacyOrderFileName          = "mods_load_order.json"
	legacyConfigFileName         = "mods_config.json"
	legacyMigratedConfigFileName = "mods_config.json.migrated"
)

type orderFile struct {
	FormatVersion int      `json:"format_version"`
	Order         []string `json:"order"`
}

type node struct {
	folder string
	pkg    int
}

func checkCtx(ctx context.Context) error {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return &lip.Error{Code: lip.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	return nil
}

func readFolders(modsDir string) ([]string, error) {
	entries, err := os.ReadDir(modsDir)
	if err != nil {
		if errors.Is(err, os.ErrNotExist) {
			return nil, nil
		}
		return nil, &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	folders := []string{}
	for _, e := range entries {
		name := e.Name()
		if !e.IsDir() || strings.HasPrefix(name, ".") {
			continue
		}
		folders = append(folders, name)
	}
	return folders, nil
}

// Compute computes the mod load order of instance with optional preferred
// ordering (prot/lip-modorder.5.scd, "Writing").
func Compute(ctx context.Context, instance string, preferred []string) ([]string, error) {
	if err := checkCtx(ctx); err != nil {
		return nil, err
	}
	folders, err := readFolders(filepath.Join(instance, "mods"))
	if err != nil || folders == nil {
		return nil, err
	}
	lf, ok, err := pkgfile.LoadWorkspace(instance)
	if err != nil || !ok {
		lf = nil
	}
	return computeOrder(folders, lf, preferred), nil
}

func computeOrder(folders []string, lock *pkgmodel.LockFile, preferred []string) []string {
	var packages []pkgmodel.LockedPackage
	side, platform := "", ""
	if lock != nil {
		packages = lock.Packages
		side, platform = lock.Side, lock.Platform
	}
	return order(folders, packages, side, platform, preferred)
}

func preferredOrder(nodes []node, preferred []string) {
	place := map[string]int{}
	for i, name := range preferred {
		if _, seen := place[name]; !seen {
			place[name] = i
		}
	}
	slices.SortStableFunc(nodes, func(a, b node) int {
		pa, oka := place[a.folder]
		pb, okb := place[b.folder]
		switch {
		case oka && okb:
			return pa - pb
		case oka:
			return -1
		case okb:
			return 1
		}
		if c := strings.Compare(ref.Fold(a.folder), ref.Fold(b.folder)); c != 0 {
			return c
		}
		return strings.Compare(a.folder, b.folder)
	})
}

func order(folders []string, packages []pkgmodel.LockedPackage, side, platform string, preferred []string) []string {
	owner := map[string]int{}
	for i, p := range packages {
		for _, f := range p.Files {
			rest, ok := strings.CutPrefix(f, "mods/")
			if !ok {
				continue
			}
			folder, _, _ := strings.Cut(rest, "/")
			if folder != "" {
				if _, seen := owner[ref.Fold(folder)]; !seen {
					owner[ref.Fold(folder)] = i
				}
			}
		}
	}
	nodes := make([]node, len(folders))
	for i, f := range folders {
		pkg, ok := owner[ref.Fold(f)]
		if !ok {
			pkg = -1
		}
		nodes[i] = node{folder: f, pkg: pkg}
	}
	preferredOrder(nodes, preferred)

	byID := map[string][]int{}
	for i := range packages {
		id := ref.Fold(packageID(&packages[i]))
		byID[id] = append(byID[id], i)
	}
	direct := make([][]int, len(packages))
	for i := range packages {
		for _, dep := range dependencyIDs(&packages[i], side, platform) {
			direct[i] = append(direct[i], byID[dep]...)
		}
	}
	reach := make([]map[int]bool, len(packages))
	reachable := func(p int) map[int]bool {
		if reach[p] != nil {
			return reach[p]
		}
		seen := map[int]bool{}
		stack := slices.Clone(direct[p])
		for len(stack) > 0 {
			q := stack[len(stack)-1]
			stack = stack[:len(stack)-1]
			if seen[q] {
				continue
			}
			seen[q] = true
			stack = append(stack, direct[q]...)
		}
		reach[p] = seen
		return seen
	}

	idx := graph.InstallOrderIndices(len(nodes), func(i int) []int {
		p := nodes[i].pkg
		if p < 0 {
			return nil
		}
		deps := reachable(p)
		var out []int
		for j, n := range nodes {
			if n.pkg >= 0 && n.pkg != p && deps[n.pkg] {
				out = append(out, j)
			}
		}
		return out
	})
	result := make([]string, len(idx))
	for k, i := range idx {
		result[k] = nodes[i].folder
	}
	return result
}

func packageID(p *pkgmodel.LockedPackage) string {
	id := install.LockedIdentity(p)
	if k := strings.IndexByte(id, '#'); k >= 0 {
		id = id[:k]
	}
	return id
}

func dependencyIDs(p *pkgmodel.LockedPackage, side, platform string) []string {
	document, err := pkgfile.Parse(p.Manifest)
	if err != nil || document == nil {
		return nil
	}
	entry := document.SelectEntry(p.Variant, side, platform)
	if entry == nil {
		return nil
	}
	var out []string
	for _, d := range entry.Deps {
		if strings.HasPrefix(d.Key, "@") {
			continue
		}
		key := pkgmodel.ExpandBare(d.Key)
		source, err := ref.Parse(key, true)
		if err != nil {
			continue
		}
		out = append(out, ref.Fold(source.Target))
	}
	return out
}

func formatContent(order []string) []byte {
	if order == nil {
		order = []string{}
	}
	var buf bytes.Buffer
	enc := json.NewEncoder(&buf)
	enc.SetEscapeHTML(false)
	enc.SetIndent("", "  ")
	_ = enc.Encode(orderFile{FormatVersion: orderFormatVersion, Order: order})
	return buf.Bytes()
}

// Write computes and atomically writes mods/.load_order.json for instance
// (prot/lip-modorder.5.scd, "Writing").
func Write(ctx context.Context, instance string, preferred []string) error {
	if err := checkCtx(ctx); err != nil {
		return err
	}
	folders, err := Compute(ctx, instance, preferred)
	if err != nil || folders == nil {
		return err
	}
	path := filepath.Join(instance, "mods", orderFileName)
	data := formatContent(folders)
	if old, err := os.ReadFile(path); err == nil && bytes.Equal(old, data) {
		return nil
	}
	tmp := path + ".tmp"
	if err := os.WriteFile(tmp, data, 0o644); err != nil {
		return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	if err := os.Rename(tmp, path); err != nil {
		_ = os.Remove(tmp)
		return &lip.Error{Code: lip.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	return nil
}

func loadOrder(folders []string, file []byte) []string {
	sorted := slices.Clone(folders)
	slices.Sort(sorted)
	if file == nil {
		return sorted
	}
	var doc map[string]json.RawMessage
	if err := json.Unmarshal(file, &doc); err != nil || doc == nil {
		return sorted
	}
	var items []json.RawMessage
	if err := json.Unmarshal(doc["order"], &items); err != nil || items == nil {
		return sorted
	}
	taken := make([]bool, len(sorted))
	out := make([]string, 0, len(sorted))
	for _, item := range items {
		var name string
		if bytes.HasPrefix(bytes.TrimSpace(item), []byte(`"`)) && json.Unmarshal(item, &name) == nil {
			for i, f := range sorted {
				if !taken[i] && strings.EqualFold(f, name) {
					taken[i] = true
					out = append(out, f)
					break
				}
			}
		}
	}
	for i, f := range sorted {
		if !taken[i] {
			out = append(out, f)
		}
	}
	return out
}

// Load reads the mod load order of instance (prot/lip-modorder.5.scd,
// "Reading").
func Load(ctx context.Context, instance string) ([]string, error) {
	if err := checkCtx(ctx); err != nil {
		return nil, err
	}
	modsDir := filepath.Join(instance, "mods")
	folders, err := readFolders(modsDir)
	if err != nil || folders == nil {
		return nil, err
	}
	data, err := os.ReadFile(filepath.Join(modsDir, orderFileName))
	if err != nil {
		data = nil
	}
	return loadOrder(folders, data), nil
}

// LegacyPreferred reads legacy preferred mod ordering from modsDirectory
// (prot/lip-modorder.5.scd, "Preferred order").
func LegacyPreferred(modsDirectory string) []string {
	files := map[string][]byte{}
	for _, name := range []string{legacyOrderFileName, legacyMigratedConfigFileName, legacyConfigFileName} {
		if data, err := os.ReadFile(filepath.Join(modsDirectory, name)); err == nil {
			files[name] = data
		} else if !errors.Is(err, os.ErrNotExist) && name == legacyOrderFileName {
			files[name] = []byte{}
		}
	}
	return legacyPreferredFrom(files)
}

func legacyPreferredFrom(files map[string][]byte) []string {
	if data, ok := files[legacyOrderFileName]; ok {
		var items []json.RawMessage
		if err := json.Unmarshal(data, &items); err != nil {
			return nil
		}
		var out []string
		for _, item := range items {
			var name string
			if bytes.HasPrefix(bytes.TrimSpace(item), []byte(`"`)) && json.Unmarshal(item, &name) == nil {
				out = append(out, name)
			}
		}
		return out
	}
	for _, name := range []string{legacyMigratedConfigFileName, legacyConfigFileName} {
		if data, ok := files[name]; ok {
			if out := legacyConfigOrder(data); len(out) > 0 {
				return out
			}
		}
	}
	return nil
}

func legacyConfigOrder(data []byte) []string {
	var items []json.RawMessage
	if err := json.Unmarshal(data, &items); err != nil {
		return nil
	}
	var names []string
	orderOf := map[string]float64{}
	for _, item := range items {
		var obj map[string]json.RawMessage
		if !bytes.HasPrefix(bytes.TrimSpace(item), []byte("{")) || json.Unmarshal(item, &obj) != nil {
			continue
		}
		rawName, rawOrder := bytes.TrimSpace(obj["name"]), bytes.TrimSpace(obj["order"])
		var name string
		var ord float64
		if !bytes.HasPrefix(rawName, []byte(`"`)) || json.Unmarshal(rawName, &name) != nil {
			continue
		}
		if len(rawOrder) == 0 || !(rawOrder[0] == '-' || '0' <= rawOrder[0] && rawOrder[0] <= '9') ||
			json.Unmarshal(rawOrder, &ord) != nil {
			continue
		}
		if _, seen := orderOf[name]; !seen {
			names = append(names, name)
		}
		orderOf[name] = math.Trunc(ord)
	}
	sort.SliceStable(names, func(i, j int) bool { return orderOf[names[i]] < orderOf[names[j]] })
	return names
}

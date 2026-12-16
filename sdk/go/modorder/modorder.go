// Package modorder computes the order the native loader loads the Mods of an
// instance in, and writes it to mods/.load_order.json before a launch
// (prot/lip-modorder.5.scd).
//
// A Mod comes after the Mods of the packages its package depends on, directly
// or through other installed packages (the dependencies recorded in
// .lip/state.json); Mods of packages that depend on each other form one group.
// Mods that do not depend on each other keep the preferred order: the names
// the launcher keeps for the instance, then the other folders by name. The
// native loader reads the file (Load) and falls back to the ordinal order of
// the names without it.
package modorder

import (
	"bytes"
	"errors"
	"math"
	"os"
	"path/filepath"
	"slices"
	"sort"
	"strings"

	json "github.com/goccy/go-json"

	"github.com/LiteLDev/lip/sdk/go/graph"
	"github.com/LiteLDev/lip/sdk/go/install"
	"github.com/LiteLDev/lip/sdk/go/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/ref"
)

// FileName is the order file, relative to the mods directory.
const FileName = ".load_order.json"

// FormatVersion is the format_version written to the order file.
const FormatVersion = 1

// File is the content of the order file.
type File struct {
	FormatVersion int `json:"format_version"`
	// Order are the Mod folder names under mods/, in load order.
	Order []string `json:"order"`
}

// node is a Mod folder and the package that owns it, if any.
type node struct {
	folder string
	pkg    int // index into the state file's packages, or -1
}

// Folders lists the mod directories of an instance: the directories
// directly in modsDir whose names do not start with '.'. It returns nil,
// nil when modsDir does not exist.
func Folders(modsDir string) ([]string, error) {
	entries, err := os.ReadDir(modsDir)
	if err != nil {
		if errors.Is(err, os.ErrNotExist) {
			return nil, nil
		}
		return nil, err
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

// Compute is the load order of the Mod folders under <instanceDir>/mods
// (prot/lip-modorder.5.scd, "Writing"), with preferred the names in the order
// the launcher keeps for the instance ("Preferred order"), nil for none. It
// is nil when the instance has no mods directory.
func Compute(instanceDir string, preferred []string) ([]string, error) {
	folders, err := Folders(filepath.Join(instanceDir, "mods"))
	if err != nil || folders == nil {
		return nil, err
	}
	lf, ok, err := pkgfile.LoadWorkspace(instanceDir)
	if err != nil || !ok {
		lf = nil
	}
	return Order(folders, lf, preferred), nil
}

// Order is the load order of the mod directories folders given the state
// file lock of the instance (nil for none) and its preferred order preferred
// (nil for none), as prot/lip-modorder.5.scd, "Writing", computes it.
func Order(folders []string, lock *pkgmodel.LockFile, preferred []string) []string {
	var packages []pkgmodel.LockedPackage
	side, platform := "", ""
	if lock != nil {
		packages = lock.Packages
		side, platform = lock.Side, lock.Platform
	}
	return order(folders, packages, side, platform, preferred)
}

// preferredOrder sorts nodes in the preferred order: each at the place of
// the first name of preferred equal to its folder, then the others by their
// folder names with A-Z folded to a-z, then by their names.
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

// order sorts folders by dependency, ties by the preferred order.
func order(folders []string, packages []pkgmodel.LockedPackage, side, platform string, preferred []string) []string {
	// The owner of a folder is the first package with a file mods/<g> or
	// below it, <g> equal to the folder ASCII case-insensitively.
	owner := map[string]int{} // folded folder name -> package index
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

	// The packages each package depends on, directly or through other
	// packages of the state file.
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

	order := graph.InstallOrderIndices(len(nodes), func(i int) []int {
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
	result := make([]string, len(order))
	for k, i := range order {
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

// dependencyIDs are the folded package ids (without variant) a package
// depends on in the entry for the workspace environment; a location without
// '/' stands for github.com/LiteLDev/<location>.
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
			continue // a fake dependency ("@modpack", "@library", ...) names no package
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

// Content is the content of a load order file that holds order:
// format_version 1, indented by two spaces, with a final line break.
func Content(order []string) []byte {
	if order == nil {
		order = []string{}
	}
	var buf bytes.Buffer
	enc := json.NewEncoder(&buf)
	enc.SetEscapeHTML(false)
	enc.SetIndent("", "  ")
	_ = enc.Encode(File{FormatVersion: FormatVersion, Order: order}) // cannot fail
	return buf.Bytes()
}

// Write computes the order with the preferred order preferred (Compute)
// and writes <instanceDir>/mods/.load_order.json atomically, leaving the
// file untouched when its content would not change. It writes nothing when
// the instance has no mods directory.
func Write(instanceDir string, preferred []string) error {
	folders, err := Compute(instanceDir, preferred)
	if err != nil || folders == nil {
		return err
	}
	path := filepath.Join(instanceDir, "mods", FileName)
	data := Content(folders)
	if old, err := os.ReadFile(path); err == nil && bytes.Equal(old, data) {
		return nil
	}
	tmp := path + ".tmp"
	if err := os.WriteFile(tmp, data, 0o644); err != nil {
		return err
	}
	if err := os.Rename(tmp, path); err != nil {
		_ = os.Remove(tmp)
		return err
	}
	return nil
}

// LoadOrder is the order in which a reader loads the mod directories
// folders given the content of the order file, nil when there is none
// (prot/lip-modorder.5.scd, "Reading"): first the folders the file's order names,
// in its order, each name compared ignoring case, each folder at most
// once; then the others in ordinal order of their names. A file that is
// not JSON, or not an object whose order is an array, gives the ordinal
// order of the names.
func LoadOrder(folders []string, file []byte) []string {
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

// Load is the order in which a reader loads the mod directories of
// <instanceDir>/mods (LoadOrder), nil when it has no mods directory.
func Load(instanceDir string) ([]string, error) {
	modsDir := filepath.Join(instanceDir, "mods")
	folders, err := Folders(modsDir)
	if err != nil || folders == nil {
		return nil, err
	}
	data, err := os.ReadFile(filepath.Join(modsDir, FileName))
	if err != nil {
		data = nil
	}
	return LoadOrder(folders, data), nil
}

// The files in which earlier versions of LeviLauncher for Android kept the
// preferred order of an instance, in mods/ (prot/lip-modorder.5.scd, "Preferred
// order").
const (
	LegacyOrderFileName          = "mods_load_order.json"
	LegacyConfigFileName         = "mods_config.json"
	LegacyMigratedConfigFileName = "mods_config.json.migrated"
)

// LegacyPreferred reads the preferred order from the earlier files of
// LeviLauncher for Android in modsDir, by the first of them that exists
// (prot/lip-modorder.5.scd, "Preferred order"); nil when none gives one.
func LegacyPreferred(modsDir string) []string {
	files := map[string][]byte{}
	for _, name := range []string{LegacyOrderFileName, LegacyMigratedConfigFileName, LegacyConfigFileName} {
		if data, err := os.ReadFile(filepath.Join(modsDir, name)); err == nil {
			files[name] = data
		} else if !errors.Is(err, os.ErrNotExist) && name == LegacyOrderFileName {
			// It exists but cannot be read: the preferred order is empty.
			files[name] = []byte{}
		}
	}
	return LegacyPreferredFrom(files)
}

// LegacyPreferredFrom is LegacyPreferred over the contents of the files
// that exist, by name.
func LegacyPreferredFrom(files map[string][]byte) []string {
	if data, ok := files[LegacyOrderFileName]; ok {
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
	for _, name := range []string{LegacyMigratedConfigFileName, LegacyConfigFileName} {
		if data, ok := files[name]; ok {
			if out := legacyConfigOrder(data); len(out) > 0 {
				return out
			}
		}
	}
	return nil
}

// legacyConfigOrder reads a mods_config.json: the names of its elements
// that are objects with a string name and a number order, each with the
// integer part of the order of the last element that gives it, ordered by
// it, those of equal order in the order of their first elements.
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
		var order float64
		if !bytes.HasPrefix(rawName, []byte(`"`)) || json.Unmarshal(rawName, &name) != nil {
			continue
		}
		if len(rawOrder) == 0 || !(rawOrder[0] == '-' || '0' <= rawOrder[0] && rawOrder[0] <= '9') ||
			json.Unmarshal(rawOrder, &order) != nil {
			continue
		}
		if _, seen := orderOf[name]; !seen {
			names = append(names, name)
		}
		orderOf[name] = math.Trunc(order)
	}
	sort.SliceStable(names, func(i, j int) bool { return orderOf[names[i]] < orderOf[names[j]] })
	return names
}

package packagefile

import (
	"encoding/json"
	"fmt"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/doc"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
)

// DraftError is a lip.toml that cannot be edited as a PackageDraft: a key
// of prot/lip.toml.5.scd holds a value of another type than the one it must
// have, which the editor has no field for, or the file is of another format.
type DraftError struct{ Message string }

func (e *DraftError) Error() string { return e.Message }

func wrong(path, typ string) *DraftError {
	return &DraftError{Message: fmt.Sprintf("%s is not %s.", path, typ)}
}

// PackageDraft is what the user edits of a package file
// (prot/lip.toml.5.scd, "Keys"), as written: each string is the template as
// written, not its rendering. Every text is what the user typed; an empty
// optional text stands for a key that is not written.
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
	// Source is the entry as it was read, whose other keys ToJSON keeps;
	// nil for a new entry.
	Source *doc.Object
}

// DependencyDraft is a dependency: the key, "<package id>" or
// "<package id>#<variant>", and the range.
type DependencyDraft struct {
	Package string
	Range   string
}

// AssetDraft is an asset of an entry.
type AssetDraft struct {
	Type  string
	URLs  []string
	Place []*PlaceDraft
	// Src is the src of an embedded asset (prot/lip.toml.5.scd, "Keys"):
	// the file of the archive of the package that the asset is; "" when the
	// asset has none.
	Src string
	// Source is the asset as it was read; nil for a new one.
	Source *doc.Object
}

// PlaceDraft is a member of place: src and dest.
type PlaceDraft struct {
	Src  string
	Dest string
	// Source is the member as it was read; nil for a new one.
	Source *doc.Object
}

// AssetTypes are the types of assets, in the order of prot/lip.toml.5.scd.
var AssetTypes = []string{"self", "zip", "mcmod", "mcpack", "mcaddon", "mcworld"}

// AllowsPlace reports whether an asset of the type may have place: any
// type but "mcmod", "mcpack", "mcaddon" and "mcworld".
func AllowsPlace(assetType string) bool {
	switch assetType {
	case "mcmod", "mcpack", "mcaddon", "mcworld":
		return false
	}
	return true
}

// HookNames are the names of the hooks, in the order of prot/lip.toml.5.scd.
var HookNames = []string{"pre_install", "post_install", "pre_uninstall", "post_uninstall"}

// NewEntryDraft is a new entry: for the server on win-x64.
func NewEntryDraft() *EntryDraft { return &EntryDraft{Side: SideServer, Platform: "win-x64"} }

// NewAssetDraft is a new asset: of type "self".
func NewAssetDraft() *AssetDraft { return &AssetDraft{Type: "self"} }

// Hook is the commands of a hook, by its index in HookNames; nil for an
// index out of range.
func (e *EntryDraft) Hook(index int) *[]string {
	switch index {
	case 0:
		return &e.PreInstall
	case 1:
		return &e.PostInstall
	case 2:
		return &e.PreUninstall
	case 3:
		return &e.PostUninstall
	}
	return nil
}

// ID is the package id of the key, without its variant: a name without '/'
// stands for a repository of LiteLDev (prot/lip-package.7.scd, "Dependency
// kinds").
func (d *DependencyDraft) ID() string {
	return pkgmodel.ExpandBare(strings.SplitN(d.Package, "#", 2)[0])
}

// NewDraft is what lip pkg init writes (prot/lip-pkg.1.scd), with the id
// given: the version 0.1.0 and one entry of the default variant for the
// server on win-x64.
func NewDraft(id string) *PackageDraft {
	return &PackageDraft{
		ID:       id,
		Version:  "0.1.0",
		Variants: []*VariantDraft{{Entries: []*EntryDraft{NewEntryDraft()}}},
	}
}

// ReadDraft is the draft of a lip.toml as written. The error is a
// *DraftError when a key that the draft has a field for holds a value of
// another type, or the format is not 4.
func ReadDraft(written *doc.Object) (*PackageDraft, error) {
	if f, ok := written.Get(FormatKey); ok {
		n, isInt := doc.IntegerMember(f)
		if _, isNumber := f.(json.Number); !isNumber || !isInt || n != Format {
			return nil, &DraftError{Message: fmt.Sprintf("%s is not %d.", FormatKey, Format)}
		}
	}
	d := &PackageDraft{}
	var err error
	if d.ID, err = stringOf(written, "id", "id"); err != nil {
		return nil, err
	}
	if d.Version, err = stringOf(written, "version", "version"); err != nil {
		return nil, err
	}
	info, err := objectOf(written, "info", "info")
	if err != nil {
		return nil, err
	}
	if info != nil {
		if d.Name, err = stringOf(info, "name", "info.name"); err != nil {
			return nil, err
		}
		if d.Description, err = stringOf(info, "description", "info.description"); err != nil {
			return nil, err
		}
		if d.Tags, err = stringsOf(info, "tags", "info.tags"); err != nil {
			return nil, err
		}
		if d.Logo, err = stringOf(info, "logo", "info.logo"); err != nil {
			return nil, err
		}
	}
	variants, err := objectOf(written, "variants", "variants")
	if err != nil {
		return nil, err
	}
	for _, name := range variants.Keys() {
		value, _ := variants.Get(name)
		path := fmt.Sprintf("variants[\"%s\"]", name)
		entries, ok := value.([]any)
		if !ok {
			return nil, wrong(path, "an array of tables")
		}
		v := &VariantDraft{Name: name}
		for i, e := range entries {
			entry, err := readEntry(e, fmt.Sprintf("%s[%d]", path, i))
			if err != nil {
				return nil, err
			}
			v.Entries = append(v.Entries, entry)
		}
		d.Variants = append(d.Variants, v)
	}
	return d, nil
}

func readEntry(node any, path string) (*EntryDraft, error) {
	obj, ok := node.(*doc.Object)
	if !ok {
		return nil, wrong(path, "a table")
	}
	e := &EntryDraft{Source: obj}
	var err error
	if e.Side, err = stringOf(obj, "side", path+".side"); err != nil {
		return nil, err
	}
	if e.Platform, err = stringOf(obj, "platform", path+".platform"); err != nil {
		return nil, err
	}
	if e.Preserve, err = stringsOf(obj, "preserve", path+".preserve"); err != nil {
		return nil, err
	}
	if e.Purge, err = stringsOf(obj, "purge", path+".purge"); err != nil {
		return nil, err
	}
	deps, err := objectOf(obj, "deps", path+".deps")
	if err != nil {
		return nil, err
	}
	for _, key := range deps.Keys() {
		v, _ := deps.Get(key)
		r, ok := v.(string)
		if !ok {
			return nil, wrong(fmt.Sprintf("%s.deps[\"%s\"]", path, key), "a string")
		}
		e.Dependencies = append(e.Dependencies, &DependencyDraft{Package: key, Range: r})
	}
	if v, ok := obj.Get("assets"); ok {
		assets, ok := v.([]any)
		if !ok {
			return nil, wrong(path+".assets", "an array of tables")
		}
		for i, a := range assets {
			asset, err := readAsset(a, fmt.Sprintf("%s.assets[%d]", path, i))
			if err != nil {
				return nil, err
			}
			e.Assets = append(e.Assets, asset)
		}
	}
	hooks, err := objectOf(obj, "hooks", path+".hooks")
	if err != nil {
		return nil, err
	}
	if hooks != nil {
		for i, name := range HookNames {
			list, err := stringsOf(hooks, name, path+".hooks."+name)
			if err != nil {
				return nil, err
			}
			*e.Hook(i) = append(*e.Hook(i), list...)
		}
	}
	return e, nil
}

func readAsset(node any, path string) (*AssetDraft, error) {
	obj, ok := node.(*doc.Object)
	if !ok {
		return nil, wrong(path, "a table")
	}
	a := &AssetDraft{Source: obj}
	var err error
	if a.Type, err = stringOf(obj, "type", path+".type"); err != nil {
		return nil, err
	}
	if a.URLs, err = stringsOf(obj, "urls", path+".urls"); err != nil {
		return nil, err
	}
	if a.Src, err = stringOf(obj, "src", path+".src"); err != nil {
		return nil, err
	}
	if v, ok := obj.Get("place"); ok {
		place, ok := v.([]any)
		if !ok {
			return nil, wrong(path+".place", "an array of tables")
		}
		for i, p := range place {
			member, ok := p.(*doc.Object)
			if !ok {
				return nil, wrong(fmt.Sprintf("%s.place[%d]", path, i), "a table")
			}
			pd := &PlaceDraft{Source: member}
			if pd.Src, err = stringOf(member, "src", fmt.Sprintf("%s.place[%d].src", path, i)); err != nil {
				return nil, err
			}
			if pd.Dest, err = stringOf(member, "dest", fmt.Sprintf("%s.place[%d].dest", path, i)); err != nil {
				return nil, err
			}
			a.Place = append(a.Place, pd)
		}
	}
	return a, nil
}

// ToJSON is the lip.toml as written with the values of the draft: original,
// when not nil, with the keys of the draft set to its values, and those that
// it leaves empty removed, every other key kept as it is; format is 4.
// original is not changed. Each entry, asset and place keeps the other keys
// of its Source.
func (d *PackageDraft) ToJSON(original *doc.Object) *doc.Object {
	result := original.Clone()
	if result == nil {
		result = doc.NewObject()
	}
	result.Set(FormatKey, json.Number(fmt.Sprint(Format)))
	result.Set("id", d.ID)
	result.Set("version", d.Version)

	// A key that is set keeps its place among the keys; a new one goes after
	// them, so the keys of a new file are in the order of prot/lip.toml.5.scd.
	current, had := result.Get("info")
	info, isObject := current.(*doc.Object)
	if !isObject {
		info, had = doc.NewObject(), false
	}
	emptyInfo := had && info.Len() == 0
	setText(info, "name", d.Name)
	setText(info, "description", d.Description)
	setList(info, "tags", d.Tags)
	setText(info, "logo", d.Logo)
	if info.Len() == 0 && !emptyInfo {
		result.Delete("info")
	} else if !had {
		result.Set("info", info)
	}

	variants := doc.NewObject()
	for _, v := range d.Variants {
		entries := make([]any, 0, len(v.Entries))
		for _, e := range v.Entries {
			entries = append(entries, e.toJSON())
		}
		variants.Set(v.Name, entries)
	}
	result.Set("variants", variants)
	return result
}

// setText sets a string key, or removes it when the text is empty.
func setText(obj *doc.Object, key, text string) {
	if text == "" {
		obj.Delete(key)
		return
	}
	if v, _ := obj.Get(key); v != text {
		obj.Set(key, text)
	}
}

// setList sets an array of strings, without its empty strings; removes it
// when nothing is left, unless it holds an empty array.
func setList(obj *doc.Object, key string, items []string) {
	var list []any
	for _, item := range items {
		if item != "" {
			list = append(list, item)
		}
	}
	current, _ := obj.Get(key)
	if len(list) == 0 {
		if a, ok := current.([]any); !ok || len(a) != 0 {
			obj.Delete(key)
		}
		return
	}
	if doc.Equal(current, list) {
		return
	}
	obj.Set(key, list)
}

func (e *EntryDraft) toJSON() *doc.Object {
	result := e.Source.Clone()
	if result == nil {
		result = doc.NewObject()
	}
	result.Set("side", e.Side)
	result.Set("platform", e.Platform)

	deps := doc.NewObject()
	for _, d := range e.Dependencies {
		if d.Package != "" {
			deps.Set(d.Package, d.Range)
		}
	}
	current, _ := result.Get("deps")
	if co, ok := current.(*doc.Object); deps.Len() > 0 || (ok && co.Len() == 0) {
		if !doc.Equal(current, deps) {
			result.Set("deps", deps)
		}
	} else {
		result.Delete("deps")
	}

	var sourceAssets []any
	sourceHasAssets := false
	if e.Source != nil {
		v, _ := e.Source.Get("assets")
		sourceAssets, sourceHasAssets = v.([]any)
	}
	assets := []any{}
	for _, a := range e.Assets {
		assets = append(assets, a.toJSON())
	}
	if len(assets) > 0 || (sourceHasAssets && len(sourceAssets) == 0) {
		if current, _ := result.Get("assets"); !doc.Equal(current, assets) {
			result.Set("assets", assets)
		}
	} else {
		result.Delete("assets")
	}

	setList(result, "preserve", e.Preserve)
	setList(result, "purge", e.Purge)

	current, had := result.Get("hooks")
	hooks, isObject := current.(*doc.Object)
	if !isObject {
		hooks, had = doc.NewObject(), false
	}
	emptyHooks := had && hooks.Len() == 0
	for i, name := range HookNames {
		setList(hooks, name, *e.Hook(i))
	}
	if hooks.Len() > 0 || emptyHooks {
		if !had {
			result.Set("hooks", hooks)
		}
	} else {
		result.Delete("hooks")
	}
	return result
}

func (a *AssetDraft) toJSON() *doc.Object {
	result := a.Source.Clone()
	if result == nil {
		result = doc.NewObject()
	}
	result.Set("type", a.Type)
	// urls is ignored for "self", but kept when it is there.
	if a.Type != "self" || result.Has("urls") {
		setList(result, "urls", a.URLs)
	}
	if a.Src != "" {
		result.Set("src", a.Src)
	} else {
		result.Delete("src")
	}
	place := []any{}
	for _, p := range a.Place {
		value := p.Source.Clone()
		if value == nil {
			value = doc.NewObject()
		}
		value.Set("src", p.Src)
		value.Set("dest", p.Dest)
		place = append(place, value)
	}
	current, _ := result.Get("place")
	if cp, ok := current.([]any); len(place) > 0 || (ok && len(cp) == 0 && AllowsPlace(a.Type)) {
		if !doc.Equal(current, place) {
			result.Set("place", place)
		}
	} else {
		result.Delete("place")
	}
	return result
}

func stringOf(obj *doc.Object, key, path string) (string, error) {
	v, ok := obj.Get(key)
	if !ok {
		return "", nil
	}
	s, ok := v.(string)
	if !ok {
		return "", wrong(path, "a string")
	}
	return s, nil
}

func stringsOf(obj *doc.Object, key, path string) ([]string, error) {
	v, ok := obj.Get(key)
	if !ok {
		return nil, nil
	}
	list, ok := v.([]any)
	if !ok {
		return nil, wrong(path, "an array of strings")
	}
	out := []string{}
	for i, item := range list {
		s, ok := item.(string)
		if !ok {
			return nil, wrong(fmt.Sprintf("%s[%d]", path, i), "a string")
		}
		out = append(out, s)
	}
	return out, nil
}

func objectOf(obj *doc.Object, key, path string) (*doc.Object, error) {
	v, ok := obj.Get(key)
	if !ok {
		return nil, nil
	}
	o, ok := v.(*doc.Object)
	if !ok {
		return nil, wrong(path, "a table")
	}
	return o, nil
}

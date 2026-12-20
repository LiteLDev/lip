// Package packagefile parses and serializes lip.toml, reads state.json, and
// runs lip pkg init and lip pkg migrate (protocol/lip-sdk.3.scd, "packagefile";
// protocol/lip.toml.5.scd; protocol/state.json.5.scd).
package packagefile

import (
	"context"
	"encoding/json"
	"errors"
	"strconv"
	"strings"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
)

// File paths relative to a workspace root (protocol/lip-workspace.7.scd, "The .lip
// directory").
const (
	StateFileName   = ".lip/state.json"
	JournalFileName = ".lip/journal"
	LockFileName    = ".lip/lock"
)

const (
	packageFileName = pkgmodel.PackageFileName
	toothFileName   = "tooth.json"
	formatVersion   = pkgmodel.Format
	formatKey       = pkgmodel.FormatKey
	sideServer      = pkgmodel.SideServer
	sideClient      = pkgmodel.SideClient
)

// Document is a parsed package file with templates rendered
// (protocol/lip.toml.5.scd; spelled PackageFile in protocol/lip-sdk.3.scd).
type Document struct {
	Format   int              `json:"format"`
	ID       string           `json:"id"`
	Version  string           `json:"version"`
	Info     *Info            `json:"info,omitempty"`
	Variants []VariantEntries `json:"variants"`

	raw *pkgmodel.Document
}

// Info is the info table of a package file (protocol/lip.toml.5.scd, "Keys").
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

// Entry is one entry of a variant (protocol/lip.toml.5.scd, "Keys").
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

// Place is one placement mapping of an asset (protocol/lip.toml.5.scd, "Places").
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

// StateFile is .lip/state.json (protocol/state.json.5.scd).
type StateFile struct {
	Format   int            `json:"format"`
	Side     string         `json:"side"`
	Platform string         `json:"platform"`
	Game     *StateGame     `json:"game,omitempty"`
	Packages []StatePackage `json:"packages"`
}

// StateGame is the game recorded in a state file (protocol/state.json.5.scd,
// game): BuildHint is "", "windows" or "linux".
type StateGame struct {
	Build     string `json:"build"`
	BuildHint string `json:"build_hint,omitempty"`
}

// StatePackage is an installed package in a state file (protocol/state.json.5.scd).
type StatePackage struct {
	Manifest       *Document                  `json:"manifest"`
	Variant        string                     `json:"variant"`
	Explicit       bool                       `json:"explicit"`
	Ref            string                     `json:"ref"`
	Commit         *string                    `json:"commit,omitempty"`
	Files          []string                   `json:"files"`
	AssetData      map[string]json.RawMessage `json:"asset_data,omitempty"`
	HooksConfirmed *string                    `json:"hooks_confirmed,omitempty"`
	Overrides      []Override                 `json:"overrides,omitempty"`
}

// Override is a file of another installed package overridden by a package
// (protocol/state.json.5.scd).
type Override struct {
	Path       string `json:"path"`
	Owner      string `json:"owner"`
	Backup     string `json:"backup"`
	Executable bool   `json:"executable,omitempty"`
}

func checkCtx(ctx context.Context) error {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return &lip.Error{Code: lip.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	return nil
}

func strPtrOrNil(s string) *string {
	if s == "" {
		return nil
	}
	cp := s
	return &cp
}

func nonNilStrings(in []string) []string {
	if in == nil {
		return []string{}
	}
	out := make([]string, len(in))
	copy(out, in)
	return out
}

func fromModelDocument(m *pkgmodel.Document) *Document {
	if m == nil {
		return nil
	}
	d := &Document{
		Format:   m.Format,
		ID:       m.ID,
		Version:  m.Version,
		Variants: make([]VariantEntries, 0, len(m.Variants)),
		raw:      m,
	}
	if m.Info != nil {
		d.Info = &Info{
			Name:        strPtrOrNil(m.Info.Name),
			Description: strPtrOrNil(m.Info.Description),
			Tags:        nonNilStrings(m.Info.Tags),
			Logo:        strPtrOrNil(m.Info.Logo),
		}
	}
	for _, v := range m.Variants {
		ve := VariantEntries{
			Name:    v.Name,
			Entries: make([]Entry, 0, len(v.Entries)),
		}
		for i := range v.Entries {
			ve.Entries = append(ve.Entries, fromModelEntry(&v.Entries[i]))
		}
		d.Variants = append(d.Variants, ve)
	}
	return d
}

func fromModelEntry(e *pkgmodel.Entry) Entry {
	deps := make([]Dependency, 0, len(e.Deps)+1)
	if e.Game != "" {
		key := pkgmodel.MinecraftID
		if e.GameVariant != "" {
			key += "#" + e.GameVariant
		}
		deps = append(deps, Dependency{Key: key, Range: e.Game})
	}
	for _, d := range e.Deps {
		deps = append(deps, Dependency{Key: d.Key, Range: d.Range})
	}
	assets := make([]Asset, 0, len(e.Assets))
	for _, a := range e.Assets {
		places := make([]Place, 0, len(a.Place))
		for _, p := range a.Place {
			places = append(places, Place{Src: p.Src, Dest: p.Dest})
		}
		assets = append(assets, Asset{
			Type:  string(a.Type),
			URLs:  nonNilStrings(a.URLs),
			Src:   strPtrOrNil(a.Src),
			Place: places,
		})
	}
	return Entry{
		Side:     e.Side,
		Platform: e.Platform,
		Deps:     deps,
		Modpack:  e.Modpack,
		Assets:   assets,
		Preserve: nonNilStrings(e.Preserve),
		Purge:    nonNilStrings(e.Purge),
		Hooks: Hooks{
			PreInstall:    nonNilStrings(e.Hooks.PreInstall),
			PostInstall:   nonNilStrings(e.Hooks.PostInstall),
			PreUninstall:  nonNilStrings(e.Hooks.PreUninstall),
			PostUninstall: nonNilStrings(e.Hooks.PostUninstall),
		},
	}
}

func toDocObject(d *Document) *doc.Object {
	root := doc.NewObject()
	f := d.Format
	if f == 0 {
		f = formatVersion
	}
	root.Set(formatKey, json.Number(strconv.Itoa(f)))
	root.Set("id", d.ID)
	root.Set("version", d.Version)
	if d.Info != nil {
		info := doc.NewObject()
		if d.Info.Name != nil && *d.Info.Name != "" {
			info.Set("name", *d.Info.Name)
		}
		if d.Info.Description != nil && *d.Info.Description != "" {
			info.Set("description", *d.Info.Description)
		}
		if len(d.Info.Tags) > 0 {
			tags := make([]any, len(d.Info.Tags))
			for i, t := range d.Info.Tags {
				tags[i] = t
			}
			info.Set("tags", tags)
		}
		if d.Info.Logo != nil && *d.Info.Logo != "" {
			info.Set("logo", *d.Info.Logo)
		}
		if info.Len() > 0 {
			root.Set("info", info)
		}
	}
	variants := doc.NewObject()
	for _, v := range d.Variants {
		entries := make([]any, 0, len(v.Entries))
		for _, e := range v.Entries {
			eo := doc.NewObject()
			eo.Set("side", e.Side)
			eo.Set("platform", e.Platform)
			deps := doc.NewObject()
			hasModpack := false
			for _, dep := range e.Deps {
				if dep.Key == pkgmodel.ModpackKey {
					hasModpack = true
				}
				deps.Set(dep.Key, dep.Range)
			}
			if e.Modpack && !hasModpack {
				deps.Set(pkgmodel.ModpackKey, pkgmodel.ModpackRange)
			}
			if deps.Len() > 0 {
				eo.Set("deps", deps)
			}
			if len(e.Assets) > 0 {
				assets := make([]any, 0, len(e.Assets))
				for _, a := range e.Assets {
					ao := doc.NewObject()
					ao.Set("type", a.Type)
					if len(a.URLs) > 0 {
						urls := make([]any, len(a.URLs))
						for i, u := range a.URLs {
							urls[i] = u
						}
						ao.Set("urls", urls)
					}
					if a.Src != nil && *a.Src != "" {
						ao.Set("src", *a.Src)
					}
					if len(a.Place) > 0 {
						places := make([]any, 0, len(a.Place))
						for _, p := range a.Place {
							po := doc.NewObject()
							po.Set("src", p.Src)
							po.Set("dest", p.Dest)
							places = append(places, po)
						}
						ao.Set("place", places)
					}
					assets = append(assets, ao)
				}
				eo.Set("assets", assets)
			}
			if len(e.Preserve) > 0 {
				pres := make([]any, len(e.Preserve))
				for i, p := range e.Preserve {
					pres[i] = p
				}
				eo.Set("preserve", pres)
			}
			if len(e.Purge) > 0 {
				pur := make([]any, len(e.Purge))
				for i, p := range e.Purge {
					pur[i] = p
				}
				eo.Set("purge", pur)
			}
			hooks := doc.NewObject()
			setHook := func(k string, list []string) {
				if len(list) == 0 {
					return
				}
				items := make([]any, len(list))
				for i, s := range list {
					items[i] = s
				}
				hooks.Set(k, items)
			}
			setHook("pre_install", e.Hooks.PreInstall)
			setHook("post_install", e.Hooks.PostInstall)
			setHook("pre_uninstall", e.Hooks.PreUninstall)
			setHook("post_uninstall", e.Hooks.PostUninstall)
			if hooks.Len() > 0 {
				eo.Set("hooks", hooks)
			}
			entries = append(entries, eo)
		}
		variants.Set(v.Name, entries)
	}
	root.Set("variants", variants)
	return root
}

// Serialize writes the package file as TOML bytes.
func (d *Document) Serialize() ([]byte, error) {
	if d == nil {
		return nil, &lip.Error{Code: lip.CodeInvalidPackage, Message: "document is nil"}
	}
	b, err := doc.MarshalTOML(toDocObject(d))
	if err != nil {
		return nil, &lip.Error{Code: lip.CodeInvalidPackage, Message: err.Error(), Err: err}
	}
	return b, nil
}

// SelectEntry selects the entry of variant for side and platform
// (protocol/lip-package.7.scd, "Resolution", step 2); nil when none matches.
func (d *Document) SelectEntry(variant, side, platform string) *Entry {
	if d == nil {
		return nil
	}
	if d.raw != nil {
		e := d.raw.SelectEntry(variant, side, platform)
		if e == nil {
			return nil
		}
		res := fromModelEntry(e)
		return &res
	}
	// Fallback when Document was constructed in Go code rather than via Parse.
	var entries []Entry
	for _, v := range d.Variants {
		if v.Name == variant {
			entries = v.Entries
			break
		}
	}
	if len(entries) == 0 {
		return nil
	}
	for i := range entries {
		if entries[i].Side == side && strings.EqualFold(entries[i].Platform, platform) {
			cp := entries[i]
			return &cp
		}
	}
	for i := range entries {
		if entries[i].Side == side && entries[i].Platform == "any" {
			cp := entries[i]
			return &cp
		}
	}
	return nil
}

// Parse reads a lip.toml document with templates rendered (protocol/lip.toml.5.scd).
func Parse(text []byte) (*Document, error) {
	m, err := pkgfile.ParseTOML(text)
	if err != nil {
		var te *doc.TOMLError
		if errors.As(err, &te) {
			return nil, &lip.Error{Code: lip.CodeTOMLParse, Message: err.Error(), Err: err}
		}
		return nil, &lip.Error{Code: lip.CodeInvalidPackage, Message: err.Error(), Err: err}
	}
	return fromModelDocument(m), nil
}

// ReadState reads the state file of workspace (protocol/state.json.5.scd); nil, nil
// when none exists.
func ReadState(workspace string) (*StateFile, error) {
	lf, ok, err := pkgfile.LoadWorkspace(workspace)
	if err != nil {
		var lfe *pkgfile.LockFormatError
		var je *doc.JSONError
		var jfe *doc.JSONFileError
		switch {
		case errors.As(err, &lfe):
			return nil, &lip.Error{Code: lip.CodeInvalidState, Message: err.Error(), Err: err}
		case errors.As(err, &je), errors.As(err, &jfe):
			return nil, &lip.Error{Code: lip.CodeJSONParse, Message: err.Error(), Err: err}
		default:
			return nil, &lip.Error{Code: lip.CodeInvalidState, Message: err.Error(), Err: err}
		}
	}
	if !ok || lf == nil {
		return nil, nil
	}
	sf := &StateFile{
		Format:   lf.Format,
		Side:     lf.Side,
		Platform: lf.Platform,
		Packages: make([]StatePackage, 0, len(lf.Packages)),
	}
	if lf.Game != nil {
		sf.Game = &StateGame{
			Build:     lf.Game.Build,
			BuildHint: lf.Game.BuildHint,
		}
	}
	for i := range lf.Packages {
		p := &lf.Packages[i]
		var manifest *Document
		if p.Manifest != nil {
			if parsed, perr := pkgfile.Parse(p.Manifest); perr == nil {
				manifest = fromModelDocument(parsed)
			}
		}
		overrides := make([]Override, 0, len(p.Overrides))
		for _, o := range p.Overrides {
			overrides = append(overrides, Override{
				Path:       o.Path,
				Owner:      o.Owner,
				Backup:     o.Backup,
				Executable: o.Executable,
			})
		}
		var assetData map[string]json.RawMessage
		if len(p.AssetData) > 0 {
			assetData = make(map[string]json.RawMessage, len(p.AssetData))
			for k, v := range p.AssetData {
				assetData[k] = append(json.RawMessage(nil), v...)
			}
		}
		sf.Packages = append(sf.Packages, StatePackage{
			Manifest:       manifest,
			Variant:        p.Variant,
			Explicit:       p.Explicit,
			Ref:            p.Ref,
			Commit:         strPtrOrNil(p.Commit),
			Files:          nonNilStrings(p.Files),
			AssetData:      assetData,
			HooksConfirmed: strPtrOrNil(p.HooksConfirmed),
			Overrides:      overrides,
		})
	}
	return sf, nil
}

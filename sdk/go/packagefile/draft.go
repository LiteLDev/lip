package packagefile

import (
	"bytes"
	"encoding/json"
	"errors"
	"fmt"
	"regexp"
	"slices"
	"strconv"
	"strings"
	"unicode/utf8"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/migrate"
	"github.com/LiteLDev/lip/sdk/go/internal/pathglob"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
	"github.com/LiteLDev/lip/sdk/go/internal/semver"
)

var utf8BOM = []byte{0xEF, 0xBB, 0xBF}

// Issue is a validation issue reported by Draft.Check.
type Issue struct {
	Key     string `json:"key"`
	Message string `json:"message"`
}

// Draft edits a lip.toml package file (prot/lip-tui.1.scd, "Package file").
type Draft struct {
	origText *string
	origObj  *doc.Object
	current  *doc.Object
	bom      bool
}

func newBlankObject(id string) *doc.Object {
	entry := doc.NewObject()
	entry.Set("side", sideServer)
	entry.Set("platform", "win-x64")
	variants := doc.NewObject()
	variants.Set("", []any{entry})
	root := doc.NewObject()
	root.Set(formatKey, json.Number(strconv.Itoa(formatVersion)))
	root.Set("id", id)
	root.Set("version", "0.1.0")
	root.Set("variants", variants)
	return root
}

// OpenDraft opens a Draft editor over an existing lip.toml, or a new draft
// when text is nil (spelled packagefile.draft in prot/lip-sdk.3.scd).
func OpenDraft(text []byte) (*Draft, error) {
	if text == nil {
		return &Draft{
			current: newBlankObject(""),
		}, nil
	}
	bom := bytes.HasPrefix(text, utf8BOM)
	if bom {
		text = text[len(utf8BOM):]
	}
	if !utf8.Valid(text) {
		return nil, &lip.Error{
			Code:    lip.CodeTOMLParse,
			Message: "The file is not valid UTF-8 text. Save it with the UTF-8 encoding.",
		}
	}
	s := string(text)
	v, _, err := doc.ParseTOMLSyntax(s)
	if err != nil {
		return nil, &lip.Error{Code: lip.CodeTOMLParse, Message: err.Error(), Err: err}
	}
	obj, ok := v.(*doc.Object)
	if !ok {
		return nil, &lip.Error{Code: lip.CodeInvalidPackage, Message: "lip.toml root must be a table"}
	}
	return &Draft{
		origText: &s,
		origObj:  obj.Clone(),
		current:  obj.Clone(),
		bom:      bom,
	}, nil
}

// Set sets key to a TOML value, or removes key when value is nil.
func (d *Draft) Set(key string, value *string) error {
	if d == nil || d.current == nil {
		return &lip.Error{Code: lip.CodeInvalidArgument, Message: "draft is nil"}
	}
	parts := splitDraftKey(key)
	if len(parts) == 0 {
		return &lip.Error{Code: lip.CodeInvalidArgument, Message: "key must not be empty"}
	}
	if value == nil {
		deleteAtPath(d.current, parts)
		return nil
	}
	parsed, err := parseDraftValue(key, *value)
	if err != nil {
		return err
	}
	return setAtPath(d.current, parts, parsed)
}

func splitDraftKey(key string) []string {
	if key == "" {
		return nil
	}
	return strings.Split(key, ".")
}

func parseDraftValue(key, raw string) (any, error) {
	// Known string fields: accept either a TOML-quoted string or a raw string.
	switch key {
	case "id", "version", "info.name", "info.description", "info.logo":
		trimmed := strings.TrimSpace(raw)
		if (strings.HasPrefix(trimmed, `"`) && strings.HasSuffix(trimmed, `"`)) ||
			(strings.HasPrefix(trimmed, `'`) && strings.HasSuffix(trimmed, `'`)) {
			if obj, err := doc.ParseTOML([]byte("v = " + trimmed)); err == nil {
				if m, ok := obj.(*doc.Object); ok {
					if v, has := m.Get("v"); has {
						return v, nil
					}
				}
			}
		}
		return raw, nil
	}
	// Try parsing as a TOML value expression.
	if obj, err := doc.ParseTOML([]byte("v = " + raw)); err == nil {
		if m, ok := obj.(*doc.Object); ok {
			if v, has := m.Get("v"); has {
				return v, nil
			}
		}
	}
	trimmed := strings.TrimSpace(raw)
	if strings.HasPrefix(trimmed, "[") || strings.HasPrefix(trimmed, "{") {
		return nil, &lip.Error{Code: lip.CodeTOMLParse, Message: fmt.Sprintf("invalid TOML value for %q: %s", key, raw)}
	}
	return raw, nil
}

func setAtPath(root *doc.Object, parts []string, val any) error {
	cur := root
	for i := 0; i < len(parts)-1; i++ {
		seg := parts[i]
		next, ok := cur.Get(seg)
		if !ok {
			child := doc.NewObject()
			cur.Set(seg, child)
			cur = child
			continue
		}
		child, ok := next.(*doc.Object)
		if !ok {
			return &lip.Error{Code: lip.CodeInvalidArgument, Message: fmt.Sprintf("segment %q is not a table", seg)}
		}
		cur = child
	}
	cur.Set(parts[len(parts)-1], val)
	return nil
}

func deleteAtPath(root *doc.Object, parts []string) {
	cur := root
	for i := 0; i < len(parts)-1; i++ {
		next, ok := cur.Get(parts[i])
		if !ok {
			return
		}
		child, ok := next.(*doc.Object)
		if !ok {
			return
		}
		cur = child
	}
	cur.Delete(parts[len(parts)-1])
}

// Save serializes the draft to TOML bytes, preserving unchanged text.
func (d *Draft) Save() []byte {
	if d == nil || d.current == nil {
		return nil
	}
	var out string
	if d.origText != nil && d.origObj != nil {
		if doc.Equal(d.origObj, d.current) {
			out = *d.origText
		} else if patched, ok := patchTOML(*d.origText, d.origObj, d.current); ok {
			out = patched
		}
	}
	if out == "" {
		if whole, err := doc.MarshalTOML(d.current); err == nil {
			out = string(whole)
		}
	}
	data := []byte(out)
	if d.bom {
		data = append(bytes.Clone(utf8BOM), data...)
	}
	return data
}

// Check validates the draft and returns all issues found.
func (d *Draft) Check() []Issue {
	issues := []Issue{}
	if d == nil || d.current == nil {
		return []Issue{{Key: "", Message: "draft is empty"}}
	}
	add := func(key, msg string) {
		if msg != "" {
			issues = append(issues, Issue{Key: key, Message: msg})
		}
	}
	if f, ok := d.current.Get(formatKey); !ok {
		add(formatKey, fmt.Sprintf("%s is required and must be %d", formatKey, formatVersion))
	} else if n, isInt := doc.IntegerMember(f); !isInt || n != formatVersion {
		add(formatKey, fmt.Sprintf("%s must be %d", formatKey, formatVersion))
	}

	if v, ok := d.current.Get("id"); !ok {
		add("id", "id is required")
	} else if s, ok := v.(string); !ok {
		add("id", "id must be a string")
	} else if msg := checkID(s); msg != "" {
		add("id", msg)
	}

	if v, ok := d.current.Get("version"); !ok {
		add("version", "version is required")
	} else if s, ok := v.(string); !ok {
		add("version", "version must be a string")
	} else if msg := checkVersion(s); msg != "" {
		add("version", msg)
	}

	if v, ok := d.current.Get("info"); ok {
		if info, ok := v.(*doc.Object); !ok {
			add("info", "info must be a table")
		} else if lv, ok := info.Get("logo"); ok {
			if ls, ok := lv.(string); !ok {
				add("info.logo", "info.logo must be a string")
			} else if ls != "" && !isTemplate(ls) && !strings.HasPrefix(ls, "https://") {
				add("info.logo", "info.logo must start with https://")
			}
		}
	}

	if v, ok := d.current.Get("variants"); !ok {
		add("variants", "variants is required")
	} else if variants, ok := v.(*doc.Object); !ok {
		add("variants", "variants must be a table")
	} else if variants.Len() == 0 {
		add("variants", "variants must have at least one variant")
	} else {
		for _, vname := range variants.Keys() {
			if vname != "" && !ref.IsValidVariant(vname) {
				add("variants."+vname, fmt.Sprintf("variant %q is not a valid variant name", vname))
			}
			val, _ := variants.Get(vname)
			entries, ok := val.([]any)
			if !ok || len(entries) == 0 {
				add("variants."+vname, "variant must have at least one entry")
				continue
			}
			seenEnv := map[string]bool{}
			for i, rawEntry := range entries {
				epath := fmt.Sprintf("variants.%s.%d", vname, i)
				eo, ok := rawEntry.(*doc.Object)
				if !ok {
					add(epath, "entry must be a table")
					continue
				}
				side, _ := eo.Get("side")
				sideStr, _ := side.(string)
				if !isTemplate(sideStr) && sideStr != sideServer && sideStr != sideClient {
					add(epath+".side", "side must be \"server\" or \"client\"")
				}
				plat, _ := eo.Get("platform")
				platStr, _ := plat.(string)
				if platStr == "" {
					add(epath+".platform", "platform is required")
				} else if !isTemplate(platStr) && !pkgfile.IsRuntime(platStr) {
					add(epath+".platform", fmt.Sprintf("platform %q is not a valid runtime identifier", platStr))
				}
				if sideStr != "" && platStr != "" {
					ek := sideStr + "\x00" + platStr
					if seenEnv[ek] {
						add(epath, fmt.Sprintf("duplicate entry for (%s, %s)", sideStr, platStr))
					}
					seenEnv[ek] = true
				}
				checkEntryDetails(epath, eo, add)
			}
		}
	}

	if len(issues) == 0 {
		if rendered, err := migrate.RenderDocument(d.current); err != nil {
			add("", "template cannot be rendered: "+err.Error())
		} else if _, err := pkgfile.Parse(rendered); err != nil {
			var fe *pkgfile.FormatError
			if errors.As(err, &fe) && strings.HasSuffix(fe.Message, ":") && fe.Err != nil {
				add("", fe.Message+" "+fe.Err.Error())
			} else {
				add("", err.Error())
			}
		}
	}
	return issues
}

func checkEntryDetails(epath string, eo *doc.Object, add func(string, string)) {
	if dv, ok := eo.Get("deps"); ok {
		if deps, ok := dv.(*doc.Object); ok {
			for _, k := range deps.Keys() {
				rv, _ := deps.Get(k)
				r, ok := rv.(string)
				if !ok {
					add(epath+".deps."+k, "dependency range must be a string")
					continue
				}
				if pkgmodel.IsVirtualDependency(k) {
					if pkgmodel.IsDefinedVirtualDependency(k) && r != pkgmodel.ModpackRange {
						add(epath+".deps."+k, fmt.Sprintf("value of %s must be %q", k, pkgmodel.ModpackRange))
					}
					continue
				}
				full := pkgmodel.ExpandBare(k)
				parsed, reason, valid := ref.TryParse(full, false)
				if !valid || parsed.Kind != ref.KindSpec || parsed.GitRef != nil {
					add(epath+".deps."+k, reason)
				}
				if variant, game, validGame := pkgmodel.GameDependency(full); game && !validGame {
					add(epath+".deps."+k, fmt.Sprintf("invalid game build hint %q", variant))
				}
				if !isTemplate(r) {
					if _, err := semver.ParseVersionRange(r); err != nil {
						add(epath+".deps."+k, err.Error())
					}
				}
			}
		}
	}
	for _, field := range []string{"preserve", "purge"} {
		if gv, ok := eo.Get(field); ok {
			if list, ok := gv.([]any); ok {
				for i, item := range list {
					if s, ok := item.(string); ok && s != "" && !isTemplate(s) {
						if _, err := pathglob.Compile(s); err != nil {
							add(fmt.Sprintf("%s.%s.%d", epath, field, i), err.Error())
						}
					}
				}
			}
		}
	}
	if av, ok := eo.Get("assets"); ok {
		if list, ok := av.([]any); ok {
			for i, item := range list {
				ao, ok := item.(*doc.Object)
				if !ok {
					continue
				}
				apath := fmt.Sprintf("%s.assets.%d", epath, i)
				tv, _ := ao.Get("type")
				ts, _ := tv.(string)
				validTypes := []string{"self", "zip", "mcmod", "mcpack", "mcaddon", "mcworld"}
				if !slices.Contains(validTypes, ts) && !isTemplate(ts) {
					add(apath+".type", fmt.Sprintf("unknown asset type %q", ts))
				}
				if pv, ok := ao.Get("place"); ok {
					if places, ok := pv.([]any); ok {
						for j, p := range places {
							po, ok := p.(*doc.Object)
							if !ok {
								continue
							}
							sv, _ := po.Get("src")
							ss, _ := sv.(string)
							dv, _ := po.Get("dest")
							ds, _ := dv.(string)
							if !isTemplate(ss) && pathRule(ss) != "" {
								add(fmt.Sprintf("%s.place.%d.src", apath, j), "invalid path: "+ss)
							}
							if !isTemplate(ds) && pathRule(ds) != "" {
								add(fmt.Sprintf("%s.place.%d.dest", apath, j), "invalid path: "+ds)
							}
						}
					}
				}
			}
		}
	}
}

func isTemplate(text string) bool {
	return strings.Contains(text, "{{") || strings.Contains(text, "{%")
}

func checkID(id string) string {
	if id == "" {
		return "id is required"
	}
	if isTemplate(id) {
		return ""
	}
	if err := ref.CheckModulePath(id); err != nil {
		var mp *ref.ModulePathError
		if errors.As(err, &mp) {
			return mp.Reason
		}
		return err.Error()
	}
	return ""
}

func checkVersion(version string) string {
	if version == "" {
		return "version is required"
	}
	if isTemplate(version) {
		return ""
	}
	if _, err := semver.Parse(version); err == nil {
		return ""
	}
	return fmt.Sprintf("version %q is not a valid SemVer 2.0.0 version", version)
}

var driveLetter = regexp.MustCompile(`^[A-Za-z]:`)

func pathRule(path string) string {
	switch {
	case strings.HasPrefix(path, "/"):
		return "/..."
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

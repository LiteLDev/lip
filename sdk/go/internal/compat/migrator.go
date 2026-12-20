package compat

import (
	"encoding/json"
	"fmt"
	"slices"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/internal/depkind"
	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/glob"
	"github.com/LiteLDev/lip/sdk/go/internal/manifest"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/semver"
)

// This file ports ToothMigrator: it converts a tooth.json of format 1–3
// (already read as format 3) into a package file (lip pkg migrate,
// protocol/lip-compatibility.7.scd, "lip pkg migrate"), agreeing with how
// "tooth.json" reads it for every environment it has an entry for. The notes
// list what is dropped or converted with another meaning, each naming the
// field of format 3 it comes from. Missing values, and dependency ranges
// that are not ranges of a package file, are asked for through ask.
//
//   - The platform of a tooth.json variant is a RID pattern, while that of an
//     entry is a RID: the RIDs a pattern stands for, those a platform that is
//     not a runtime identifier stands for, and those the variants without a
//     platform apply to, are asked for.
//   - Each label becomes a variant with an entry for each RID, holding the
//     variants of the label merged for the RID and converted as "tooth.json"
//     converts them; a RID whose merged variants have an asset of type tar,
//     tgz or uncompressed has no entry.
//   - The side of an entry follows the dependency of its merged variants on
//     LeviLamina: the client for its variant "client" (or "client_y"), the
//     server for any other variant, and both without such a dependency.
//   - Then the client variants take the form LeviLamina has had since its
//     first package file (moveToLeviLaminaPackageFile).
//   - A dependency on the game written as github.com/LiteLDev/bds is written
//     as github.com/LiteLDev/minecraft, the name writers use
//     (protocol/lip-package.7.scd, "Dependency kinds").

// Asker asks the user for a value: it asks question until check returns ""
// for the answer, and returns that answer. An error (such as no terminal to
// ask on) makes the migration fail.
type Asker func(question string, check func(answer string) string) (string, error)

const leviLaminaID = "github.com/LiteLDev/LeviLamina"

// firstLeviLaminaPackageFile is the first version of LeviLamina with a
// package file. It has no variant "client": its variant "" has an entry for
// each side.
var firstLeviLaminaPackageFile = semver.MustParse("26.60.8")

var knownScripts = []string{"pre_install", "install", "post_install", "pre_uninstall", "uninstall", "post_uninstall"}

// MigrateTooth is ToothMigrator.Migrate: the package file migrated from a
// tooth.json read as format 3, as a document, and the notes.
func MigrateTooth(t *Tooth, ask Asker) (*doc.Object, []string, error) {
	if t.nullVersion {
		return nil, nil, fmt.Errorf("the %s has \"version\": null; set its version and run"+
			" 'lip pkg migrate' again", ToothFileName)
	}
	if t.nullVariants {
		return nil, nil, fmt.Errorf("the %s has \"variants\": null; set its variants and run"+
			" 'lip pkg migrate' again", ToothFileName)
	}
	c := &migration{tooth: t, ask: ask, ranges: map[[2]string]string{}}
	document := doc.NewObject()
	document.Set(pkgmodel.FormatKey, json.Number(fmt.Sprint(pkgmodel.Format)))
	document.Set("id", t.ID)
	document.Set("version", t.Version.String())
	if t.info != nil {
		info, _ := convertInfo(t.info)
		document.Set("info", info)
		if avatar, ok := stringMember(t.info, "avatar_url"); ok && avatar != "" && !IsLogo(avatar) {
			c.notes = append(c.notes, fmt.Sprintf("info.avatar_url: '%s' does not start with"+
				" \"https://\", which info.logo of lip.toml must; it was dropped. Set info.logo to"+
				" the https URL of the logo image.", avatar))
		}
	}
	variants, err := c.variants()
	if err != nil {
		return nil, nil, err
	}
	document.Set("variants", variants)
	return document, c.notes, nil
}

type migration struct {
	tooth *Tooth
	ask   Asker
	notes []string
	// ranges holds the answers for dependency ranges that are not ranges of
	// a package file, by dependency and range, so each is asked once.
	ranges map[[2]string]string
}

// isPattern reports whether a tooth.json platform is a pattern.
func isPattern(s string) bool { return strings.ContainsAny(s, "*?[") }

// variantRef is a variant of the tooth.json with the platform it stands for
// (a platform that is not a runtime identifier is replaced by each RID it
// stands for).
type variantRef struct {
	label, platform string
}

func (c *migration) variants() (*doc.Object, error) {
	tv := c.tooth.m.Variants
	patterns := map[string][]string{}
	for _, v := range tv {
		if isPattern(v.Platform) {
			if _, ok := patterns[v.Platform]; !ok {
				rids, err := c.askRIDs(fmt.Sprintf("the platforms (RIDs, comma-separated) the"+
					" platform pattern '%s' stands for", v.Platform), v.Platform)
				if err != nil {
					return nil, err
				}
				patterns[v.Platform] = rids
			}
		}
	}
	literals := map[string][]string{}
	for _, v := range tv {
		if v.Platform != "" && !isPattern(v.Platform) && !IsRuntime(v.Platform) {
			if _, ok := literals[v.Platform]; !ok {
				rids, err := c.askRIDs(fmt.Sprintf("the platforms (RIDs, comma-separated, e.g."+
					" win-x64) the platform '%s', which is not a runtime identifier, stands for",
					v.Platform), "")
				if err != nil {
					return nil, err
				}
				literals[v.Platform] = rids
			}
		}
	}
	// The variants with each literal platform replaced by the RIDs it
	// stands for: the tooth is read again with them, so that merging sees
	// them as such.
	t := c.tooth
	if len(literals) > 0 {
		replaced, err := t.withLiteralPlatforms(literals)
		if err != nil {
			return nil, err
		}
		t = replaced
	}

	var anyRID []string
	if slices.ContainsFunc(t.m.Variants, func(v manifest.Variant) bool { return v.Platform == "" }) {
		rids, err := c.askRIDs("the platforms (RIDs, comma-separated, e.g. win-x64) the variants"+
			" without a platform apply to", "")
		if err != nil {
			return nil, err
		}
		anyRID = rids
	}

	variants := doc.NewObject()
	add := func(label string, entry *doc.Object) {
		list, _ := variants.Get(label)
		entries, _ := list.([]any)
		variants.Set(label, append(entries, entry))
	}
	var labels []string
	for _, v := range t.m.Variants {
		if !slices.Contains(labels, v.Label) {
			labels = append(labels, v.Label)
		}
	}
	for _, label := range labels {
		var rids []string
		for _, v := range t.m.Variants {
			if v.Label != label {
				continue
			}
			var these []string
			switch {
			case v.Platform == "":
				these = anyRID
			case isPattern(v.Platform):
				these = patterns[v.Platform]
			default:
				these = []string{v.Platform}
			}
			for _, r := range these {
				if !slices.Contains(rids, r) {
					rids = append(rids, r)
				}
			}
		}
		for _, rid := range rids {
			merged, err := t.getVariant(label, rid)
			if err != nil {
				if mf, ok := err.(*mergeFailure); ok {
					return nil, fmt.Errorf("Cannot migrate %s: the variants labeled '%s' cannot be"+
						" merged for %s, because %s; lip v0.37.0 could not install them for %s either."+
						" Fix these variants in %s so that each dependency is declared, and each kind"+
						" of script is set, in only one of the variants that apply to %s, then run"+
						" 'lip pkg migrate' again.", ToothFileName, label, rid, mf.reason, rid,
						ToothFileName, rid)
				}
				return nil, fmt.Errorf("Cannot migrate %s: %w", ToothFileName, err)
			}
			if merged == nil {
				continue
			}
			content, err := c.content(merged, rid, fmt.Sprintf("variants (label '%s', %s)", label, rid))
			if err != nil {
				return nil, err
			}
			if content == nil {
				continue
			}
			for _, side := range sidesOf(merged) {
				entry := doc.NewObject()
				entry.Set("side", side)
				entry.Set("platform", rid)
				for _, k := range content.Keys() {
					v, _ := content.Get(k)
					entry.Set(k, doc.Clone(v))
				}
				add(label, entry)
			}
		}
	}
	c.notes = moveToLeviLaminaPackageFile(variants, c.notes)
	c.notes = writeGameAsMinecraft(variants, c.notes)
	return variants, nil
}

// withLiteralPlatforms is the tooth with each variant whose platform is a
// key of literals replaced by one variant for each RID it stands for.
func (t *Tooth) withLiteralPlatforms(literals map[string][]string) (*Tooth, error) {
	out := *t
	out.m = new(manifest.Manifest)
	*out.m = *t.m
	out.m.Variants = nil
	out.raw = nil
	for i, v := range t.m.Variants {
		rids, ok := literals[v.Platform]
		if !ok {
			out.m.Variants = append(out.m.Variants, v)
			out.raw = append(out.raw, t.raw[i])
			continue
		}
		for _, r := range rids {
			nv := v
			nv.Platform = r
			out.m.Variants = append(out.m.Variants, nv)
			raw := t.raw[i].Clone()
			raw.Set("platform", r)
			out.raw = append(out.raw, raw)
		}
	}
	return &out, nil
}

// clientBuildBase is ToothCompat.ClientBuildBase: for a client variant of
// the tooth.json era ("client", or "client_" followed by y), the variant of
// a package file that holds its client entries ("", or y).
func clientBuildBase(label string) (string, bool) {
	if label == "client" {
		return "", true
	}
	if rest, ok := strings.CutPrefix(label, "client_"); ok && rest != "" {
		return rest, true
	}
	return "", false
}

func splitKey(key string) (path, variant string) {
	if i := strings.LastIndexByte(key, '#'); i >= 0 {
		return key[:i], key[i+1:]
	}
	return key, ""
}

// sidesOf is the sides of the entries for merged variants: the client when
// they depend on a client variant of LeviLamina, the server when they
// depend on another variant of it, and both when they do not depend on it.
func sidesOf(m *mergedVariant) []string {
	found, client := false, false
	for _, d := range m.deps {
		path, variant := splitKey(d.ID)
		if !equalFoldASCII(path, leviLaminaID) {
			continue
		}
		found = true
		if _, ok := clientBuildBase(variant); ok {
			client = true
		}
	}
	switch {
	case !found:
		return []string{pkgmodel.SideServer, pkgmodel.SideClient}
	case client:
		return []string{pkgmodel.SideClient}
	}
	return []string{pkgmodel.SideServer}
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

// content is the content of an entry for merged variants, converted as
// "tooth.json" converts it, without side and platform, with each
// dependency range that is not a range of a package file asked for; nil when
// the variant has no entry for the RID.
func (c *migration) content(m *mergedVariant, rid, field string) (*doc.Object, error) {
	content, err := convertEntryNoted(m, pkgmodel.SideServer, rid, &c.notes, field)
	if err != nil {
		return nil, fmt.Errorf("Cannot migrate %s: %w", ToothFileName, err)
	}
	if content == nil {
		return nil, nil
	}
	content.Delete("side")
	content.Delete("platform")
	for _, d := range m.deps {
		if depkind.IsFake(d.ID) {
			continue
		}
		if _, err := semver.ParseVersionRange(d.Range); err == nil {
			continue
		}
		key := [2]string{d.ID, d.Range}
		answer, ok := c.ranges[key]
		if !ok {
			answer, err = c.ask(fmt.Sprintf("a version range of lip.toml for %s.dependencies[\"%s\"],"+
				" whose range '%s' is not one", field, d.ID, d.Range), func(a string) string {
				if _, err := semver.ParseVersionRange(a); err != nil {
					return fmt.Sprintf("'%s' is not a version range.", a)
				}
				return ""
			})
			if err != nil {
				return nil, err
			}
			if _, err := semver.ParseVersionRange(answer); err != nil {
				return nil, fmt.Errorf("'%s' is not a version range", answer)
			}
			c.ranges[key] = answer
		}
		deps, _ := content.Get("deps")
		deps.(*doc.Object).Set(d.ID, answer)
	}
	for _, p := range m.preserve {
		if !strings.Contains(strings.ReplaceAll(p, `\`, "/"), "/") {
			c.notes = append(c.notes, fmt.Sprintf("%s.preserve_files: '%s' has no '/', so tooth.json"+
				" also matched it against file names in every directory; it became '**/%s'.", field, p, p))
		}
	}
	return content, nil
}

// askRIDs asks for a non-empty list of RIDs, each matching pattern when it
// is not "".
func (c *migration) askRIDs(question, pattern string) ([]string, error) {
	var g *glob.Glob
	if pattern != "" {
		var err error
		if g, err = glob.Compile(pattern); err != nil {
			return nil, fmt.Errorf("Cannot migrate %s: the platform '%s' is not a valid pattern",
				ToothFileName, pattern)
		}
	}
	check := func(a string) string {
		rids := splitList(a)
		if len(rids) == 0 {
			return "enter at least one RID, e.g. win-x64."
		}
		for _, r := range rids {
			if !IsRuntime(r) {
				return fmt.Sprintf("'%s' is not a runtime identifier.", r)
			}
		}
		if g != nil {
			for _, r := range rids {
				if !g.Match(r) {
					return fmt.Sprintf("'%s' does not match '%s'.", r, pattern)
				}
			}
		}
		return ""
	}
	answer, err := c.ask(question, check)
	if err != nil {
		return nil, err
	}
	if problem := check(answer); problem != "" {
		return nil, fmt.Errorf("the answer for %s is not valid: %s", question, problem)
	}
	return splitList(answer), nil
}

func splitList(text string) []string {
	var out []string
	for _, s := range strings.Split(text, ",") {
		s = strings.TrimSpace(s)
		if s != "" && !slices.Contains(out, s) {
			out = append(out, s)
		}
	}
	return out
}

func objectEntries(variants *doc.Object, label string) []any {
	v, _ := variants.Get(label)
	list, _ := v.([]any)
	return list
}

// moveToLeviLaminaPackageFile moves the migrated variants from the client
// variants of the tooth.json era to the form LeviLamina has had since its
// first package file (protocol/lip-compatibility.7.scd, "lip pkg migrate").
// Dependencies on client variants of other packages are kept, with a note.
func moveToLeviLaminaPackageFile(variants *doc.Object, notes []string) []string {
	moved := map[*doc.Object]string{}
	noted := map[[2]string]bool{}
	for _, label := range variants.Keys() {
		for _, e := range objectEntries(variants, label) {
			entry := e.(*doc.Object)
			dv, ok := entry.Get("deps")
			if !ok {
				continue
			}
			deps := dv.(*doc.Object)
			name := label
			if name == "" {
				name = `""`
			}
			side, _ := stringMember(entry, "side")
			platform, _ := stringMember(entry, "platform")
			field := fmt.Sprintf("variants.%s (%s, %s).deps", name, side, platform)
			for _, key := range slices.Clone(deps.Keys()) {
				path, variant := splitKey(key)
				target, ok := clientBuildBase(variant)
				if !ok {
					continue
				}
				if !equalFoldASCII(path, leviLaminaID) {
					if !noted[[2]string{label, key}] {
						noted[[2]string{label, key}] = true
						notes = append(notes, fmt.Sprintf("%s[\"%s\"]: was kept. If %s has moved to"+
							" lip.toml without the variant \"%s\", depend on the variant of it that has a"+
							" client entry instead.", field, key, path, variant))
					}
					continue
				}
				text, _ := stringMember(deps, key)
				raised, ok := raiseToPackageFile(text)
				if !ok {
					continue
				}
				newKey := path
				if target != "" {
					newKey = path + "#" + target
				}
				if slices.ContainsFunc(deps.Keys(), func(k string) bool { return sameDependency(k, newKey) }) {
					notes = append(notes, fmt.Sprintf("%s[\"%s\"]: was kept, as the entry also depends on %s.",
						field, key, newKey))
					continue
				}
				deps.Delete(key)
				deps.Set(newKey, raised)
				moved[entry] = target
				note := fmt.Sprintf("%s[\"%s\"]: became \"%s\" = \"%s\". Since %s, LeviLamina has no"+
					" variant \"%s\"; its variant \"%s\" has the client build.", field, key, newKey, raised,
					firstLeviLaminaPackageFile, variant, target)
				if raised != text {
					note += fmt.Sprintf(" The range '%s' was raised to '%s', as on a client the variant"+
						" \"%s\" of earlier versions is the server build; this entry no longer installs"+
						" with those.", text, raised, target)
				}
				notes = append(notes, note)
			}
		}
	}

	for _, label := range slices.Clone(variants.Keys()) {
		target, ok := clientBuildBase(label)
		if !ok {
			continue
		}
		from := objectEntries(variants, label)
		var movable []*doc.Object
		for _, e := range from {
			entry := e.(*doc.Object)
			side, _ := stringMember(entry, "side")
			if to, ok := moved[entry]; ok && to == target && side == pkgmodel.SideClient {
				movable = append(movable, entry)
			}
		}
		if len(movable) == 0 {
			continue
		}
		targetName := `""`
		if target != "" {
			targetName = `"` + target + `"`
		}
		to := objectEntries(variants, target)
		for _, entry := range movable {
			platform, _ := stringMember(entry, "platform")
			if slices.ContainsFunc(to, func(e any) bool {
				s, _ := stringMember(e.(*doc.Object), "side")
				p, _ := stringMember(e.(*doc.Object), "platform")
				return s == pkgmodel.SideClient && p == platform
			}) {
				notes = append(notes, fmt.Sprintf("variants.%s (client, %s): was kept, as the variant"+
					" %s already has an entry for the client and %s. Since %s, a client installs the"+
					" variant %s of LeviLamina, not \"%s\".", label, platform, targetName, platform,
					firstLeviLaminaPackageFile, targetName, label))
				continue
			}
			from = slices.DeleteFunc(from, func(e any) bool { return e.(*doc.Object) == entry })
			to = append(to, entry)
			notes = append(notes, fmt.Sprintf("variants.%s (client, %s): became an entry of the"+
				" variant %s, as LeviLamina has the client build in its variant %s since %s.",
				label, platform, targetName, targetName, firstLeviLaminaPackageFile))
		}
		if len(to) == 0 {
			variants.Delete(target)
		} else {
			variants.Set(target, to)
		}
		if len(from) == 0 {
			variants.Delete(label)
		} else {
			variants.Set(label, from)
		}
	}
	return notes
}

// sameDependency reports whether two dependency keys name the same package
// and variant, ignoring ASCII case.
func sameDependency(a, b string) bool { return equalFoldASCII(a, b) }

// raiseToPackageFile is the range of the versions of a range from the first
// version of LeviLamina with a package file on, or the range as written
// when it admits no earlier version; ok is false when it admits no version
// from that one on.
func raiseToPackageFile(text string) (string, bool) {
	r, err := semver.ParseRange(text)
	if err != nil {
		return "", false
	}
	raised, changed, ok := r.RaiseTo(firstLeviLaminaPackageFile)
	if !ok {
		return "", false
	}
	if !changed {
		return text, true
	}
	return raised.String(), true
}

// writeGameAsMinecraft writes each dependency on the game named
// github.com/LiteLDev/bds[#v], v a build of the game ("", "windows" or
// "linux"), as one on github.com/LiteLDev/minecraft[#v], keeping its place
// among the dependencies; a client entry drops v, as the client game has no
// builds. An entry that already names minecraft is left as it is.
func writeGameAsMinecraft(variants *doc.Object, notes []string) []string {
	for _, label := range variants.Keys() {
		for _, e := range objectEntries(variants, label) {
			entry := e.(*doc.Object)
			dv, ok := entry.Get("deps")
			if !ok {
				continue
			}
			deps := dv.(*doc.Object)
			if slices.ContainsFunc(deps.Keys(), func(k string) bool {
				path, _ := splitKey(pkgmodel.ExpandBare(k))
				return equalFoldASCII(path, pkgmodel.MinecraftID)
			}) {
				continue
			}
			side, _ := stringMember(entry, "side")
			renamed := doc.NewObject()
			var from, to []string
			for _, k := range deps.Keys() {
				v, _ := deps.Get(k)
				path, variant := splitKey(pkgmodel.ExpandBare(k))
				if equalFoldASCII(path, pkgmodel.BDSID) && pkgmodel.IsGameBuild(variant) {
					from = append(from, k)
					k = pkgmodel.MinecraftID
					// A build is one of the server: the client game has none.
					if variant != "" && side != pkgmodel.SideClient {
						k += "#" + variant
					}
					to = append(to, k)
				}
				renamed.Set(k, v)
			}
			if len(from) == 0 {
				continue
			}
			entry.Set("deps", renamed)
			name := label
			if name == "" {
				name = `""`
			}
			platform, _ := stringMember(entry, "platform")
			for i := range from {
				notes = append(notes, fmt.Sprintf("variants.%s (%s, %s).deps[\"%s\"]: became \"%s\", the"+
					" name of the game in lip.toml.", name, side, platform, from[i], to[i]))
			}
		}
	}
	return notes
}

// DroppedFields is ToothMigrator.DroppedFields: notes for the fields of a
// raw tooth.json (root, a doc value) that its format 3 form does not keep:
// dependencies of formats 1 and 2 whose range the migration to format 3
// could not read, prerequisites of format 2, and scripts of format 3 other
// than the six install and uninstall hooks.
func DroppedFields(root any, t *Tooth) []string {
	var notes []string
	o, _ := root.(*doc.Object)
	fv, _ := FormatVersion(root)
	switch fv {
	case 1, 2:
		kept := map[string]bool{}
		for _, v := range t.m.Variants {
			for _, d := range v.Dependencies {
				kept[d.ID] = true
			}
		}
		dependencies := func(e any) *doc.Object {
			eo, ok := e.(*doc.Object)
			if !ok {
				return nil
			}
			d, _ := eo.Get("dependencies")
			do, _ := d.(*doc.Object)
			return do
		}
		rootDeps := dependencies(o)
		var effective []*doc.Object
		if p, ok := o.Get("platforms"); ok {
			if list, ok := p.([]any); ok && len(list) > 0 {
				for _, e := range list {
					if d := dependencies(e); d != nil {
						effective = append(effective, d)
					} else {
						effective = append(effective, rootDeps)
					}
				}
			}
		}
		if effective == nil {
			effective = []*doc.Object{rootDeps}
		}
		var seen []string
		for _, d := range effective {
			for _, k := range d.Keys() {
				if !slices.Contains(seen, k) {
					seen = append(seen, k)
				}
			}
		}
		for _, k := range seen {
			if !kept[k] {
				notes = append(notes, fmt.Sprintf("dependencies[\"%s\"]: its range cannot be read in"+
					" tooth.json format 3, so it was dropped (lip installs this tooth.json without it,"+
					" too); add it to dependencies by hand.", k))
			}
		}
		if p, ok := o.Get("prerequisites"); ok {
			if po, ok := p.(*doc.Object); ok && po.Len() > 0 {
				notes = append(notes, "prerequisites: has no equivalent in lip.toml and was dropped;"+
					" declare the packages that must already be installed as dependencies instead.")
			}
		}
	case 3:
		v, _ := o.Get("variants")
		list, _ := v.([]any)
		for i, item := range list {
			vo, ok := item.(*doc.Object)
			if !ok {
				continue
			}
			s, _ := vo.Get("scripts")
			scripts, ok := s.(*doc.Object)
			if !ok {
				continue
			}
			for _, name := range scripts.Keys() {
				value, _ := scripts.Get(name)
				arr, isArray := value.([]any)
				empty := isArray && len(arr) == 0
				if !slices.Contains(knownScripts, name) && !empty {
					notes = append(notes, fmt.Sprintf("variants[%d].scripts.%s: lip.toml only has install"+
						" and uninstall hooks; it was dropped.", i, name))
				}
			}
		}
	}
	return notes
}

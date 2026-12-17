package catalog

import (
	"regexp"
	"sort"
	"strings"
	"time"
	"unicode"
	"unicode/utf8"
)

var (
	allCategories   = []string{"mod", "modpack", "addon", "world", "library"}
	hiddenPackages  = map[string]bool{"levilamina": true, "levilamina-loc": true, "crashlogger": true}
	hiddenTags      = map[string]bool{"levilamina": true, "ll": true, "mod": true, "plugin": true, "native": true, "client": true, "server": true, "minecraft-bedrock": true}
	hiddenTagPrefix = []string{"platform:", "type:"}
	licenseFamilies = []string{"permissive", "weak-copyleft", "copyleft", "other", "none"}
	licenseOverride = map[string]string{
		"copper-lamp/bschat":   "AGPL-3.0",
		"ieckseyr/hologramlib": "MIT",
	}
	licenseFamilyRes = []struct {
		family string
		re     *regexp.Regexp
	}{
		{"permissive", regexp.MustCompile(`^(?:MIT|APACHE-2\.0|BSD-.+|ISC|ZLIB|CC0-1\.0|UNLICENSE|0BSD)$`)},
		{"weak-copyleft", regexp.MustCompile(`^(?:LGPL-.+|MPL-2\.0|EPL-2\.0)$`)},
		{"copyleft", regexp.MustCompile(`^(?:A?GPL-.+)$`)},
	}
	llFilterRe = regexp.MustCompile(`(\d+\.\d+\.\d+(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?)`)
)

func featuredGroupMap() map[string]*FeaturedTag {
	m := map[string]*FeaturedTag{}
	for i := range FeaturedTags {
		f := &FeaturedTags[i]
		m[f.ID] = f
		for _, a := range f.Aliases {
			m[a] = f
		}
	}
	return m
}

// LicenseFamily returns the license family of an SPDX license string.
func LicenseFamily(license string) string {
	if license == "" {
		return "none"
	}
	id := strings.ToUpper(license)
	for _, f := range licenseFamilyRes {
		if f.re.MatchString(id) {
			return f.family
		}
	}
	return "other"
}

func licenseOf(id, license string) string {
	parts := strings.Split(strings.ToLower(id), "/")
	if len(parts) > 2 {
		parts = parts[len(parts)-2:]
	}
	if o, ok := licenseOverride[strings.Join(parts, "/")]; ok {
		return o
	}
	return license
}

// Categories returns the categories of pkg ("mod", "modpack", "addon",
// "world", "library").
func Categories(pkg Package) []string {
	if len(pkg.Kinds) > 0 {
		return append([]string(nil), pkg.Kinds...)
	}
	if pkg.Modpack {
		return []string{"modpack"}
	}
	return []string{"mod"}
}

func isHiddenPackage(p Package) bool {
	name := strings.ToLower(strings.TrimSpace(p.Name))
	id := strings.ToLower(strings.TrimSpace(p.Identifier))
	parts := splitNonEmpty(id, "/")
	last := ""
	if len(parts) > 0 {
		last = parts[len(parts)-1]
	}
	return hiddenPackages[name] || hiddenPackages[id] || hiddenPackages[last]
}

func normalizeTag(tag string) string {
	return strings.TrimPrefix(strings.ToLower(strings.TrimSpace(tag)), "category:")
}

func isHiddenTag(tag string) bool {
	if tag == "" || hiddenTags[tag] {
		return true
	}
	for _, p := range hiddenTagPrefix {
		if strings.HasPrefix(tag, p) {
			return true
		}
	}
	return false
}

func visibleTags(tags []string) []string {
	out := []string{}
	seen := map[string]bool{}
	for _, t := range tags {
		n := normalizeTag(t)
		if seen[n] {
			continue
		}
		seen[n] = true
		if !isHiddenTag(n) {
			out = append(out, n)
		}
	}
	return out
}

func tagKeys(tags []string, groups map[string]*FeaturedTag) []string {
	out := []string{}
	for _, t := range tags {
		n := normalizeTag(t)
		if isHiddenTag(n) {
			continue
		}
		k := n
		if f, ok := groups[n]; ok {
			k = f.ID
		}
		if !containsStr(out, k) {
			out = append(out, k)
		}
	}
	return out
}

func pkgGameVersions(p Package) []string {
	if p.Games == nil {
		return nil
	}
	var out []string
	for _, g := range p.Games.Client {
		if !containsStr(out, g) {
			out = append(out, g)
		}
	}
	for _, g := range p.Games.Server {
		if !containsStr(out, g) {
			out = append(out, g)
		}
	}
	return out
}

func pkgLoaderRanges(p Package) []string {
	var pv *Variant
	for i := range p.Variants {
		if p.Variants[i].Key == p.PreferredVariant {
			pv = &p.Variants[i]
			break
		}
	}
	if pv == nil && len(p.Variants) > 0 {
		pv = &p.Variants[0]
	}
	if pv == nil {
		return nil
	}
	var out []string
	for _, vv := range pv.Versions {
		for _, r := range vv.LoaderRanges {
			if !containsStr(out, r) {
				out = append(out, r)
			}
		}
	}
	return out
}

// Search filters and sorts packages as levimc.org does.
func Search(packages []Package, query Query) []Package {
	groups := featuredGroupMap()
	visible := make([]Package, 0, len(packages))
	orderIdx := make(map[string]int, len(packages))
	for i, p := range packages {
		if !isHiddenPackage(p) {
			visible = append(visible, p)
			orderIdx[p.Identifier] = i
		}
	}
	scores := scorePackages(visible, query.Text, groups)

	llVersion := ""
	if query.LoaderVersion != nil && strings.TrimSpace(*query.LoaderVersion) != "" && query.Loaders != nil && len(query.Loaders.byGame) > 0 {
		n := normalizeSemver(*query.LoaderVersion)
		if m := llFilterRe.FindStringSubmatch(n); m != nil {
			llVersion = m[1]
		} else {
			llVersion = n
		}
	}

	matched := make([]Package, 0, len(visible))
	for _, p := range visible {
		if scores != nil {
			if _, ok := scores[p.Identifier]; !ok {
				continue
			}
		}
		if llVersion != "" {
			if !compatible(llVersion, pkgLoaderRanges(p)) {
				continue
			}
		}
		if !matchFilters(p, query, groups) {
			continue
		}
		matched = append(matched, p)
	}

	sortSearchResults(matched, query.Sort, scores, orderIdx)
	return matched
}

func matchFilters(p Package, q Query, groups map[string]*FeaturedTag) bool {
	if len(q.Category) > 0 {
		ok := false
		for _, c := range Categories(p) {
			if containsStr(q.Category, c) {
				ok = true
				break
			}
		}
		if !ok {
			return false
		}
	}
	if len(q.GameVersions) > 0 {
		gvs := pkgGameVersions(p)
		ok := false
		for _, want := range q.GameVersions {
			if containsStr(gvs, want) {
				ok = true
				break
			}
		}
		if !ok {
			return false
		}
	}
	tags := tagKeys(p.Tags, groups)
	for _, inc := range q.Tags.Include {
		if !containsStr(tags, inc) {
			return false
		}
	}
	for _, exc := range q.Tags.Exclude {
		if containsStr(tags, exc) {
			return false
		}
	}
	if len(q.License) > 0 {
		lic := ""
		if p.License != nil {
			lic = strings.ToLower(*p.License)
		}
		fam := LicenseFamily(lic)
		ok := false
		for _, want := range q.License {
			if want == fam || strings.ToLower(want) == lic {
				ok = true
				break
			}
		}
		if !ok {
			return false
		}
	}
	if len(q.Deps) > 0 {
		depsLower := map[string]bool{}
		for d := range p.Deps {
			depsLower[strings.ToLower(d)] = true
		}
		for _, want := range q.Deps {
			if !depsLower[strings.ToLower(want)] {
				return false
			}
		}
	}
	if len(q.Authors) > 0 {
		ok := false
		for _, a := range q.Authors {
			if strings.EqualFold(a, p.Owner) {
				ok = true
				break
			}
		}
		if !ok {
			return false
		}
	}
	return true
}

func parseTimeMillis(s string) int64 {
	for _, layout := range []string{time.RFC3339Nano, time.RFC3339, "2006-01-02"} {
		if t, err := time.Parse(layout, strings.TrimSpace(s)); err == nil {
			return t.UnixMilli()
		}
	}
	return 0
}

func sortSearchResults(list []Package, sortKey string, scores map[string]int, orderIdx map[string]int) {
	sign64 := func(v int64) int {
		if v > 0 {
			return 1
		}
		if v < 0 {
			return -1
		}
		return 0
	}
	signF := func(v float64) int {
		if v > 0 {
			return 1
		}
		if v < 0 {
			return -1
		}
		return 0
	}
	sort.SliceStable(list, func(i, j int) bool {
		a, b := list[i], list[j]
		var d int
		switch sortKey {
		case "popularity", "stars":
			d = signF(a.Percentile - b.Percentile)
			if d == 0 {
				d = sign64(parseTimeMillis(b.Updated) - parseTimeMillis(a.Updated))
			}
		case "updated":
			d = sign64(parseTimeMillis(b.Updated) - parseTimeMillis(a.Updated))
			if d == 0 {
				d = signF(a.Percentile - b.Percentile)
			}
		case "newest":
			d = sign64(parseTimeMillis(b.Created) - parseTimeMillis(a.Created))
			if d == 0 {
				d = signF(a.Percentile - b.Percentile)
			}
		default:
			if scores != nil {
				d = scores[b.Identifier] - scores[a.Identifier]
			}
			if d == 0 {
				d = orderIdx[a.Identifier] - orderIdx[b.Identifier]
			}
		}
		if d != 0 {
			return d < 0
		}
		return strings.Compare(strings.ToLower(a.Identifier), strings.ToLower(b.Identifier)) < 0
	})
}

type searchField struct {
	text   string
	weight int
}

func isWordRune(r rune) bool { return unicode.IsLetter(r) || unicode.IsNumber(r) }

func matchQuality(text, token string) int {
	best := 0
	for from := 0; from <= len(text); {
		i := strings.Index(text[from:], token)
		if i < 0 {
			break
		}
		at := from + i
		start := at == 0
		if !start {
			r, _ := utf8.DecodeLastRuneInString(text[:at])
			start = !isWordRune(r)
		}
		end := at+len(token) >= len(text)
		if !end {
			r, _ := utf8.DecodeRuneInString(text[at+len(token):])
			end = !isWordRune(r)
		}
		q := 1
		if start {
			q = 2
			if end {
				q = 3
			}
		}
		if q > best {
			best = q
		}
		if best == 3 {
			break
		}
		from = at + 1
	}
	return best
}

func isQuerySep(r rune) bool { return unicode.IsSpace(r) || r == ',' || r == '，' || r == '、' }

func scorePackages(pkgs []Package, query string, groups map[string]*FeaturedTag) map[string]int {
	q := strings.ToLower(strings.TrimSpace(query))
	if q == "" {
		return nil
	}
	var tokens []string
	for _, t := range strings.FieldsFunc(q, isQuerySep) {
		if !containsStr(tokens, t) {
			tokens = append(tokens, t)
		}
	}
	scores := map[string]int{}
	for _, p := range pkgs {
		var tagWords []string
		seen := map[string]bool{}
		addWord := func(s string) {
			if !seen[s] {
				seen[s] = true
				tagWords = append(tagWords, s)
			}
		}
		for _, t := range visibleTags(p.Tags) {
			addWord(t)
			if f, ok := groups[t]; ok {
				for _, l := range f.Labels {
					addWord(l)
				}
			}
		}
		parts := strings.Split(p.Identifier, "/")
		repo := ""
		if len(parts) > 1 {
			repo = strings.Join(parts[1:], " ")
		}
		fields := []searchField{
			{strings.ToLower(p.Name), 3},
			{strings.ToLower(repo + " " + p.Owner), 2},
			{strings.ToLower(strings.Join(tagWords, " ")), 2},
			{strings.ToLower(p.Description), 1},
		}
		total := 0
		all := true
		for _, token := range tokens {
			score := 0
			for _, f := range fields {
				score += f.weight * matchQuality(f.text, token)
			}
			if score == 0 {
				all = false
				break
			}
			total += score
		}
		if !all {
			continue
		}
		if fields[0].text == q {
			total += 100
		}
		scores[p.Identifier] = total
	}
	return scores
}

func byFrequency(values []string) []string {
	n := map[string]int{}
	var keys []string
	for _, v := range values {
		if _, ok := n[v]; !ok {
			keys = append(keys, v)
		}
		n[v]++
	}
	sort.SliceStable(keys, func(i, j int) bool {
		if n[keys[i]] != n[keys[j]] {
			return n[keys[i]] > n[keys[j]]
		}
		return localeCompare(keys[i], keys[j]) < 0
	})
	return keys
}

// CollectFacets computes the filter facet values offered by packages
// (spelled catalog.facets in prot/lip-sdk.3.scd; named CollectFacets in Go so
// Facets is the struct).
func CollectFacets(packages []Package) Facets {
	groups := featuredGroupMap()
	o := Facets{
		Category:     append([]string{}, allCategories...),
		GameVersions: []string{},
		Tags:         []string{},
		License:      []LicenseFacet{},
		Deps:         []string{},
		Authors:      []string{},
	}
	var tags, deps, authors, licenses []string
	for _, p := range packages {
		for _, g := range pkgGameVersions(p) {
			if !containsStr(o.GameVersions, g) {
				o.GameVersions = append(o.GameVersions, g)
			}
		}
		tags = append(tags, tagKeys(p.Tags, groups)...)
		for d := range p.Deps {
			deps = append(deps, d)
		}
		if p.Owner != "" {
			authors = append(authors, p.Owner)
		}
		if p.License != nil {
			licenses = append(licenses, *p.License)
		} else {
			licenses = append(licenses, "")
		}
	}
	sort.SliceStable(o.GameVersions, func(i, j int) bool {
		return compareVersionsDotted(o.GameVersions[i], o.GameVersions[j]) > 0
	})
	counted := byFrequency(tags)
	for _, f := range FeaturedTags {
		if containsStr(counted, f.ID) {
			o.Tags = append(o.Tags, f.ID)
		}
	}
	for _, t := range counted {
		if f, ok := groups[t]; !ok || f.ID != t {
			o.Tags = append(o.Tags, t)
		}
	}
	for _, fam := range licenseFamilies {
		var ids []string
		found := false
		for _, l := range licenses {
			if LicenseFamily(l) != fam {
				continue
			}
			found = true
			if l != "" {
				ids = append(ids, l)
			}
		}
		if found {
			o.License = append(o.License, LicenseFacet{Family: fam, IDs: byFrequency(ids)})
		}
	}
	o.Deps = byFrequency(deps)
	o.Authors = byFrequency(authors)
	return o
}

package catalog

import (
	"encoding/json"
	"reflect"
	"testing"
)

// The catalogue logic against the shared fixture's index (245 mods, the
// real index.json of version 5, testdata/README.md). The expected values are
// those of the site's code (levimc.org mods/src/lib/{catalog-query,search}.ts
// at liteldev.github.io 975ef48) on these bytes, except where noted: the
// game versions are those of the client (Package.GameVersions, a launcher's
// filter), and what depends on the featured tags and the license overrides
// follows this package's tables (featured.go, licenses.go), older than the
// site's: they still fold "visual", "hud", "teleport", "anticheat" and
// "protocol" into featured tags, and lack the site's overrides that give two
// mods the index lists as NOASSERTION the license CC-BY-NC-SA-4.0.

func packageIDs(list []*Package) []string {
	out := []string{}
	for _, p := range list {
		out = append(out, p.Identifier)
	}
	return out
}

func TestSharedCatalogOptions(t *testing.T) {
	pkgs := sharedCatalog(t)
	if len(pkgs) != 245 {
		t.Fatalf("mods = %d", len(pkgs))
	}
	o := Options(pkgs)
	// The site agrees up to "worldgen"; it features "visual" and "hud" next.
	if got := o.Tags[:20]; !reflect.DeepEqual(got, []string{
		"adventure", "economy", "equipment", "food", "game-mechanics", "library", "management", "optimization", "social",
		"storage", "technology", "transportation", "utility", "worldgen", "lse", "gmlib", "immersive", "audio", "quickjs",
		"recipes",
	}) {
		t.Fatalf("tags = %q", got)
	}
	if contains(o.Tags, "magic") {
		t.Fatal("a featured tag no mod has is not offered")
	}
	if !reflect.DeepEqual(o.License, []LicenseOption{
		{LicensePermissive, []string{"MIT", "CC0-1.0", "Apache-2.0", "BSD-3-Clause", "Unlicense"}},
		{LicenseWeakCopyleft, []string{"LGPL-3.0", "MPL-2.0"}},
		{LicenseCopyleft, []string{"GPL-3.0", "AGPL-3.0"}},
		{LicenseOther, []string{"NOASSERTION"}},
		{LicenseNone, nil},
	}) {
		t.Fatalf("license = %+v", o.License)
	}
	if got := o.Deps[:3]; !reflect.DeepEqual(got, []string{"github.com/LiteLDev/LeviLamina",
		"github.com/GroupMountain/GMLIB-Release", "github.com/GroupMountain/ModAPI-Release"}) {
		t.Fatalf("deps = %q", got)
	}
	if got := o.Authors[:3]; !reflect.DeepEqual(got, []string{"sh-ayu", "MiracleForest", "GroupMountain"}) {
		t.Fatalf("authors = %q", got)
	}
	// The client's games of every mod (games.client), newest first.
	if !reflect.DeepEqual(o.GameVersions, []string{"1.26.60", "1.26.51", "1.26.40", "1.26.32", "1.26.20", "1.26.10",
		"1.21.132", "1.21.124"}) {
		t.Fatalf("game versions = %q", o.GameVersions)
	}
}

func TestSharedCatalogCounts(t *testing.T) {
	r := Run(sharedCatalog(t), Query{})
	if len(r.Matched) != 245 {
		t.Fatalf("matched = %d", len(r.Matched))
	}
	if got := packageIDs(r.Matched[:3]); !reflect.DeepEqual(got, []string{"github.com/LiteLDev/Arke",
		"github.com/GamingPrince76/Levi-Freecam", "github.com/LiteLDev/LegacyScriptEngine"}) {
		t.Fatalf("relevance without a search = %q, want the index order", got)
	}
	// visual, hud and protocol count as utility, anticheat as management,
	// teleport as transportation (featured.go); the site agrees on the
	// others.
	want := map[string]int{"adventure": 2, "economy": 3, "equipment": 1, "food": 1, "game-mechanics": 12, "library": 19,
		"management": 8, "optimization": 7, "social": 3, "storage": 4, "technology": 4, "transportation": 3, "utility": 92,
		"worldgen": 2, "visual": 0, "hud": 0, "teleport": 0, "anticheat": 0, "protocol": 0, "gmlib": 6, "lse": 12, "pland": 2}
	for k, n := range want {
		if r.Counts.Tags[k] != n {
			t.Errorf("tags[%s] = %d, want %d", k, r.Counts.Tags[k], n)
		}
	}
	if !reflect.DeepEqual(r.Counts.License, map[string]int{
		"permissive": 93, "weak-copyleft": 27, "copyleft": 75, "other": 8, "none": 42,
		"MIT": 58, "CC0-1.0": 25, "Apache-2.0": 7, "BSD-3-Clause": 2, "Unlicense": 1, "LGPL-3.0": 26, "MPL-2.0": 1,
		"GPL-3.0": 53, "AGPL-3.0": 22, "NOASSERTION": 8,
	}) {
		t.Fatalf("license counts = %v", r.Counts.License)
	}
}

func TestSharedCatalogFilters(t *testing.T) {
	pkgs := sharedCatalog(t)
	run := func(q Query) []string { return packageIDs(Run(pkgs, q).Matched) }
	if got := run(Query{Tags: Facet{Inc: []string{"economy"}}}); !reflect.DeepEqual(got,
		[]string{"github.com/Nico6719/YEssential", "github.com/LiteLDev/LegacyMoney", "github.com/carefly/RLXMoney"}) {
		t.Fatalf("economy = %q", got)
	}
	// featured.go folds more tags into library than the site (229).
	if n := len(run(Query{Tags: Facet{Exc: []string{"library"}}})); n != 226 {
		t.Fatalf("-library = %d", n)
	}
	for q, n := range map[string]int{"permissive": 93, "GPL-3.0": 53, "none": 42} {
		if got := len(run(Query{License: []string{q}})); got != n {
			t.Errorf("license %s = %d, want %d", q, got, n)
		}
	}
	if n := len(run(Query{License: []string{"permissive", "LGPL-3.0"}})); n != 119 {
		t.Fatalf("license values are OR: %d", n)
	}
	if got := run(Query{Deps: []string{"github.com/liteldev/legacyscriptengine"}}); !reflect.DeepEqual(got,
		[]string{"github.com/Nico6719/YEssential", "github.com/superx101/CALL"}) {
		t.Fatalf("dep LSE = %q", got)
	}
	if n := len(run(Query{Authors: []string{"liteldev"}})); n != 10 {
		t.Fatalf("author = %d", n)
	}
	// The client's games: 9 mods run on the client of 1.21.124, none on
	// that of 1.21.80, which only servers list.
	if n := len(run(Query{GameVersions: []string{"1.21.124"}})); n != 9 {
		t.Fatalf("game version 1.21.124 = %d", n)
	}
	if n := len(run(Query{GameVersions: []string{"1.21.80"}})); n != 0 {
		t.Fatalf("game version 1.21.80 = %d", n)
	}
	// The launcher's side and platform: the client on Windows x64.
	client := 0
	for _, p := range pkgs {
		if contains(p.Side, TargetSide) && contains(p.Platform, "win-x64") {
			client++
		}
	}
	if client != 171 {
		t.Fatalf("client win-x64 = %d", client)
	}
}

func TestSharedCatalogSearch(t *testing.T) {
	pkgs := sharedCatalog(t)
	run := func(text string) []string { return packageIDs(Run(pkgs, Query{Text: text}).Matched) }
	if got := run("land"); !reflect.DeepEqual(got, []string{"github.com/IceBlcokMC/PLand",
		"github.com/IceBlcokMC/PLand-LegacyRemoteCallApi", "github.com/lwenk/PlandProjectileFix", "github.com/MiracleForest/GloamingForest"}) {
		t.Fatalf("land = %q", got)
	}
	if got := SearchCatalog(pkgs, "land"); !reflect.DeepEqual(got, map[string]int{"github.com/IceBlcokMC/PLand": 14,
		"github.com/IceBlcokMC/PLand-LegacyRemoteCallApi": 8, "github.com/lwenk/PlandProjectileFix": 5,
		"github.com/MiracleForest/GloamingForest": 2}) {
		t.Fatalf("land scores = %v", got)
	}
	if got := run("领地"); !reflect.DeepEqual(got, []string{"github.com/IceBlcokMC/PLand"}) {
		t.Fatalf("领地 = %q", got)
	}
	if got := run("teleport"); !reflect.DeepEqual(got, []string{"github.com/engsr6982/TeleportSystem",
		"github.com/MiracleForest/Bedstones", "github.com/carefly/RLXTeleport", "github.com/ZMBlocks/LL-TpOfflinePlayer"}) {
		t.Fatalf("teleport = %q", got)
	}
	// Featured labels in every language; teleport is transportation
	// (featured.go), which the site's table no longer says.
	if got := run("交通运输"); !reflect.DeepEqual(got, []string{"github.com/Nico6719/YEssential",
		"github.com/MiracleForest/Bedstones", "github.com/engsr6982/TeleportSystem"}) {
		t.Fatalf("交通运输 = %q", got)
	}
	if got := run("lse waila"); !reflect.DeepEqual(got, []string{"github.com/ZMBlocks/LSE_Waila"}) {
		t.Fatalf("every word is required: %q", got)
	}
	if SearchCatalog(pkgs, "  ") != nil {
		t.Fatal("an empty search scores nothing")
	}
}

func TestSharedCatalogSorts(t *testing.T) {
	pkgs := sharedCatalog(t)
	first := func(sort string) []string { return packageIDs(Run(pkgs, Query{Sort: sort}).Matched[:3]) }
	for sort, want := range map[string][]string{
		SortPopularity: {"github.com/LiteLDev/LegacyScriptEngine", "github.com/LiteLDev/Arke", "github.com/GlacieTeam/Glacie"},
		SortUpdated:    {"github.com/zhyion071/LegalBedrockCosmos-LL-ANDROID", "github.com/VENOM-P2-GM/BetterTools", "github.com/AFAlimru/Tessera"},
		SortNewest:     {"github.com/zhyion071/LegalBedrockCosmos-LL-ANDROID", "github.com/VENOM-P2-GM/BetterTools", "github.com/Electrocharge/Better-Third-Person"},
	} {
		if got := first(sort); !reflect.DeepEqual(got, want) {
			t.Errorf("%s = %q, want %q", sort, got, want)
		}
	}
}

func TestTagsAndLicenses(t *testing.T) {
	if NormalizeTag(" Category:Utility ") != "utility" {
		t.Fatal("NormalizeTag")
	}
	if got := VisibleTags([]string{"platform:levilamina", "type:mod", "LeviLamina", "client", "Shader", "shader", "lse", "pland:library"}); !reflect.DeepEqual(got, []string{"shader", "lse", "pland:library"}) {
		t.Fatalf("visible = %q", got)
	}
	if TagKey("money") != "economy" || TagKey("pland:library") != "library" || TagKey("type:mod") != "" {
		t.Fatal("TagKey")
	}
	if got := TagFacet([]string{"tp", "-teleport", "money", "mod"}); !reflect.DeepEqual(got, Facet{Inc: []string{"economy"}, Exc: []string{"transportation"}}) {
		t.Fatalf("TagFacet = %+v", got)
	}
	f := FeaturedTagsOf([]string{"tp", "waystones", "money", "custom"})
	if len(f) != 2 || f[0].Tag.ID != "economy" || f[1].Tag.ID != "transportation" || !reflect.DeepEqual(f[1].Raw, []string{"tp", "waystones"}) {
		t.Fatalf("featured = %+v", f)
	}
	if got := PlainTagsOf([]string{"tp", "custom", "type:mod"}); !reflect.DeepEqual(got, []string{"custom"}) {
		t.Fatalf("plain = %q", got)
	}
	for spdx, fam := range map[string]string{"mit": LicensePermissive, "BSD-2-Clause": LicensePermissive, "LGPL-2.1": LicenseWeakCopyleft,
		"AGPL-3.0": LicenseCopyleft, "NOASSERTION": LicenseOther, "": LicenseNone} {
		if got := LicenseFamily(spdx); got != fam {
			t.Errorf("LicenseFamily(%q) = %s, want %s", spdx, got, fam)
		}
	}
	if LicenseOf("github.com/Copper-Lamp/BSChat", "NOASSERTION") != "AGPL-3.0" || LicenseOf("github.com/Ieckseyr/HologramLib", "") != "MIT" {
		t.Fatal("license overrides")
	}
	for in, want := range map[string]string{"1.21.50.07": "1.21.50", "1.26.051.1": "1.26.51", "latest": "latest"} {
		if got := CatalogGameVersion(in); got != want {
			t.Errorf("CatalogGameVersion(%q) = %q", in, got)
		}
	}
	games := []string{"1.26.60", "1.26.51", "1.21.132"}
	for in, want := range map[string]string{"latest": "1.26.60", "1.26.51": "1.26.51", "1.26.51.01": "1.26.51", "1.26": "1.26.60", "1.21": "1.21.132"} {
		if got, ok := ResolveGameVersion(games, in); !ok || got != want {
			t.Errorf("ResolveGameVersion(%q) = %q %v, want %q", in, got, ok, want)
		}
	}
	if _, ok := ResolveGameVersion(games, "1.20"); ok {
		t.Error("ResolveGameVersion(1.20) matched")
	}
}

func TestCategoryFilter(t *testing.T) {
	detail := func(id, latest string, versions string) *Detail {
		var d Detail
		doc := `{"id":"` + id + `","name":"` + id + `","side":["client"],"platform":["win-x64"],` + latest + `"versions":[` + versions + `]}`
		if err := json.Unmarshal([]byte(doc), &d); err != nil {
			t.Fatal(err)
		}
		return &d
	}
	entry := func(version, deps string) string {
		return `{"version":"` + version + `","variants":{"":[{"side":"client","platform":"win-x64","deps":{` + deps + `}}]}}`
	}
	// The catalogue's kinds, those of the latest version, decide
	// (prot/lip-catalog.7.scd, "Members"), not the virtual dependency
	// "@modpack" of an entry.
	pack := detail("github.com/a/pack", `"kinds":["modpack"],`, entry("2.0.0", `"@modpack":"*"`)+","+entry("1.0.0", ""))
	// A modpack before, a mod now.
	former := detail("github.com/a/former", `"kinds":["mod"],`, entry("2.0.0", "")+","+entry("1.0.0", `"@modpack":"*"`))
	named := detail("github.com/a/named", `"latest":{"variant":"","version":"1.0.0"},"kinds":["modpack"],`, entry("2.0.0-rc.1", "")+","+entry("1.0.0", `"@modpack":"*"`))
	mod := detail("github.com/a/mod", "", entry("1.0.0", `"github.com/a/b":"^1.0.0"`))
	idx := buildWin([]*Detail{pack, former, named, mod})
	if len(idx.Packages) != 4 {
		t.Fatalf("packages = %d", len(idx.Packages))
	}
	cats := []string{}
	for _, p := range idx.Packages {
		cats = append(cats, CategoryOf(p))
	}
	if !reflect.DeepEqual(cats, []string{"modpack", "mod", "modpack", "mod"}) {
		t.Fatalf("categories = %q", cats)
	}
	if o := Options(idx.Packages); !reflect.DeepEqual(o.Category, []string{"mod", "modpack", "addon", "world", "library"}) {
		t.Fatalf("category options = %q", o.Category)
	}
	for _, tc := range []struct {
		category []string
		want     []string
	}{
		{nil, []string{"github.com/a/pack", "github.com/a/former", "github.com/a/named", "github.com/a/mod"}},
		{[]string{"modpack"}, []string{"github.com/a/pack", "github.com/a/named"}},
		{[]string{"mod"}, []string{"github.com/a/former", "github.com/a/mod"}},
		{[]string{"mod", "modpack"}, []string{"github.com/a/pack", "github.com/a/former", "github.com/a/named", "github.com/a/mod"}},
	} {
		r := Run(idx.Packages, Query{Category: tc.category})
		if got := packageIDs(r.Matched); !reflect.DeepEqual(got, tc.want) {
			t.Errorf("category %q = %q, want %q", tc.category, got, tc.want)
		}
		// An OR group: each option counted as if it were the only one.
		if !reflect.DeepEqual(r.Counts.Category, map[string]int{"mod": 2, "modpack": 2, "addon": 0, "world": 0, "library": 0}) {
			t.Errorf("category %q counts = %v", tc.category, r.Counts.Category)
		}
	}
	// Other filters narrow the category counts.
	r := Run(idx.Packages, Query{Category: []string{"modpack"}, Deps: []string{"github.com/a/b"}})
	if len(r.Matched) != 0 || !reflect.DeepEqual(r.Counts.Category, map[string]int{"mod": 1, "modpack": 0, "addon": 0, "world": 0, "library": 0}) {
		t.Fatalf("with a dependency = %q %v", packageIDs(r.Matched), r.Counts.Category)
	}
	known, unknown := CategoryValues([]string{"MODPACK", " mod ", "modpack", "plugin"})
	if !reflect.DeepEqual(known, []string{"mod", "modpack"}) || !reflect.DeepEqual(unknown, []string{"plugin"}) {
		t.Fatalf("CategoryValues = %q %q", known, unknown)
	}
	if known, _ := CategoryValues([]string{"World", "addon"}); !reflect.DeepEqual(known, []string{"addon", "world"}) {
		t.Fatalf("CategoryValues(addon, world) = %q", known)
	}
}

func TestCategoryKinds(t *testing.T) {
	detail := func(id, kinds, deps string) *Detail {
		var d Detail
		doc := `{"id":"` + id + `","name":"` + id + `","side":["client"],"platform":["win-x64"],` + kinds +
			`"versions":[{"version":"1.0.0","variants":{"":[{"side":"client","platform":"win-x64","deps":{` + deps + `}}]}}]}`
		if err := json.Unmarshal([]byte(doc), &d); err != nil {
			t.Fatal(err)
		}
		return &d
	}
	idx := buildWin([]*Detail{
		detail("github.com/a/mod", `"kinds":["mod"],`, ""),
		detail("github.com/a/both", `"kinds":["addon","mod"],`, ""),
		detail("github.com/a/addon", `"kinds":["addon"],`, ""),
		detail("github.com/a/world", `"kinds":["world","skin"],`, ""),
		// a modpack is only a modpack; without kinds, a mod, whatever its
		// entries depend on
		detail("github.com/a/odd", `"kinds":["mod","modpack"],`, ""),
		detail("github.com/a/old", "", `"@modpack":"*"`),
		detail("github.com/a/none", `"kinds":[],`, ""),
	})
	got := [][]string{}
	for _, p := range idx.Packages {
		got = append(got, CategoriesOf(p))
	}
	want := [][]string{{"mod"}, {"mod", "addon"}, {"addon"}, {"world"}, {"modpack"}, {"mod"}, {"mod"}}
	if !reflect.DeepEqual(got, want) {
		t.Fatalf("kinds = %q, want %q", got, want)
	}
	for _, tc := range []struct {
		category []string
		want     []string
	}{
		{[]string{"addon"}, []string{"github.com/a/both", "github.com/a/addon"}},
		{[]string{"mod"}, []string{"github.com/a/mod", "github.com/a/both", "github.com/a/old", "github.com/a/none"}},
		{[]string{"world", "modpack"}, []string{"github.com/a/world", "github.com/a/odd"}},
	} {
		r := Run(idx.Packages, Query{Category: tc.category})
		if got := packageIDs(r.Matched); !reflect.DeepEqual(got, tc.want) {
			t.Errorf("category %q = %q, want %q", tc.category, got, tc.want)
		}
		if !reflect.DeepEqual(r.Counts.Category, map[string]int{"mod": 4, "modpack": 1, "addon": 2, "world": 1, "library": 0}) {
			t.Errorf("category %q counts = %v", tc.category, r.Counts.Category)
		}
	}
}

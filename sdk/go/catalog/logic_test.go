package catalog

import (
	"encoding/json"
	"os"
	"path/filepath"
	"reflect"
	"testing"
)

func idsOf(pkgs []*Package) []string {
	out := []string{}
	for _, p := range pkgs {
		out = append(out, p.Name)
	}
	return out
}

func TestSearch(t *testing.T) {
	idx := fixtureIndex(t)
	db := fixtureDB()
	// CrashLogger is hidden; relevance without a search is the index order.
	got := idsOf(Search(idx.Packages, Query{}))
	if !reflect.DeepEqual(got, []string{"LegacyMoney", "LHolo", "LegacyScriptEngine"}) {
		t.Fatalf("all = %v", got)
	}
	for _, p := range idx.Packages {
		p.Percentile = map[string]float64{"LegacyScriptEngine": 0, "LegacyMoney": 0.25, "LHolo": 0.5}[p.Name]
	}
	got = idsOf(Search(idx.Packages, Query{Sort: SortPopularity}))
	if !reflect.DeepEqual(got, []string{"LegacyScriptEngine", "LegacyMoney", "LHolo"}) {
		t.Fatalf("popularity = %v", got)
	}
	// Game version: the catalogue's game versions, any of them.
	got = idsOf(Search(idx.Packages, Query{GameVersions: []string{"1.26.51"}}))
	if !reflect.DeepEqual(got, []string{"LegacyMoney", "LHolo"}) {
		t.Fatalf("game 1.26.51 = %v", got)
	}
	// LeviLamina: the preferred variant must accept it.
	got = idsOf(Search(idx.Packages, Query{LoaderVersion: "v26.60.4", DB: db}))
	if !reflect.DeepEqual(got, []string{"LegacyMoney", "LHolo"}) {
		t.Fatalf("loader 26.60.4 = %v", got)
	}
	// Without the database the LeviLamina filter is off.
	if n := len(Search(idx.Packages, Query{LoaderVersion: "26.60.4"})); n != 3 {
		t.Fatalf("no db: %d results", n)
	}
	got = idsOf(Search(idx.Packages, Query{Text: "ECONOMY"}))
	if !reflect.DeepEqual(got, []string{"LegacyMoney"}) {
		t.Fatalf("keyword = %v", got)
	}
	got = idsOf(Search(idx.Packages, Query{Sort: SortUpdated}))
	if got[0] != "LHolo" {
		t.Fatalf("updated = %v", got)
	}
	got = idsOf(Search(idx.Packages, Query{Tags: TagFacet([]string{"money"})}))
	if !reflect.DeepEqual(got, []string{"LegacyMoney"}) {
		t.Fatalf("tag money (economy) = %v", got)
	}
	got = idsOf(Search(idx.Packages, Query{Authors: []string{"liteldev"}}))
	if !reflect.DeepEqual(got, []string{"LegacyMoney", "LegacyScriptEngine"}) {
		t.Fatalf("author = %v", got)
	}
	got = idsOf(Search(idx.Packages, Query{License: []string{LicenseCopyleft}}))
	if !reflect.DeepEqual(got, []string{"LHolo"}) {
		t.Fatalf("license = %v", got)
	}
	if n := len(Search(idx.Packages, Query{Deps: []string{"GITHUB.COM/liteldev/levilamina"}})); n != 3 {
		t.Fatalf("deps: %d results", n)
	}
	// license= reads families in any case and SPDX ids as a mod spells them.
	known, unknown := LicenseValues([]string{"Permissive", "mit", "MIT", "WTFPL", "NONE"},
		FacetOptions{License: []LicenseOption{{Family: LicensePermissive, IDs: []string{"MIT"}}, {Family: LicenseNone}}})
	if !reflect.DeepEqual(known, []string{"permissive", "MIT", "none"}) || !reflect.DeepEqual(unknown, []string{"WTFPL"}) {
		t.Fatalf("license values = %v %v", known, unknown)
	}
	if !reflect.DeepEqual(Sorts, []string{"relevance", "popularity", "updated", "newest"}) {
		t.Fatalf("sorts = %v", Sorts)
	}
}

func TestMapperAndListing(t *testing.T) {
	idx := fixtureIndex(t)
	m := NewMapper(idx)
	mods := []ModInfo{
		{Name: "LegacyMoney", Version: "0.9.1", Folder: "LegacyMoney"},
		{Name: "LegacyScriptEngine-lua", Version: "0.9.0", Folder: "client_lua"},
		{Name: "LSE QuickJs", Version: "0.9.0", Folder: "legacy-script-engine-client_quickjs"},
		{Name: "MyTool", Version: "1.0.0", Folder: "MyTool"},
		{Name: "LeviLamina", Version: "26.60.4", Folder: "LeviLamina"},
	}
	mapped := m.Map(mods)
	if st := mapped["LegacyMoney"]; st.Source != SourceUnique || st.Mapping != MappingName || st.TargetVersion != "0.9.2" || !st.CanUpdate {
		t.Fatalf("LegacyMoney = %+v", st)
	}
	if st := mapped["client_lua"]; st.Source != SourceUnique || st.Mapping != MappingSelfVariant || st.MatchedAlias != "client_lua" || st.CanUpdate {
		t.Fatalf("client_lua (exact alias) = %+v", st)
	}
	if st := mapped["legacy-script-engine-client_quickjs"]; st.Source != SourceUnique || st.MatchedAlias != "client_quickjs" {
		t.Fatalf("quickjs (fuzzy alias) = %+v", st)
	}
	if st := mapped["MyTool"]; st.Source != SourceNone {
		t.Fatalf("MyTool = %+v", st)
	}
	if st := mapped["LeviLamina"]; st.Source != SourceLeviLamina {
		t.Fatalf("LeviLamina = %+v", st)
	}
	cands := Candidates(mapped)
	if !reflect.DeepEqual(cands, []string{"github.com/LiteLDev/LegacyMoney", "github.com/LiteLDev/LegacyScriptEngine"}) {
		t.Fatalf("candidates = %v", cands)
	}
	visible := mods[:4]
	states := map[string]InstallState{
		LookupKey("github.com/LiteLDev/LegacyMoney"): {Installed: true, Explicit: true, InstalledVersion: "0.9.1"},
		// LSE is not installed through the package manager: its folders stay local.
		LookupKey("github.com/LiteLDev/LegacyScriptEngine"): {},
	}
	enabled := map[string]bool{"LegacyMoney": true, "client_lua": true}
	l := BuildListing(visible, mapped, states, enabled)
	if len(l.Groups) != 1 || l.Groups[0].PackageName != "LegacyMoney" || !l.Groups[0].CanUpdate || !l.Groups[0].AllEnabled {
		t.Fatalf("groups = %+v", l.Groups)
	}
	var names []string
	for _, it := range l.Items {
		names = append(names, it.Mod.Name)
	}
	if !reflect.DeepEqual(names, []string{"LegacyScriptEngine-lua", "LSE QuickJs", "MyTool"}) {
		t.Fatalf("items = %v", names)
	}
	// A failed query keeps self-variant groups.
	states[LookupKey("github.com/LiteLDev/LegacyScriptEngine")] = InstallState{Error: "ERR_PKG_QUERY_FAILED"}
	l = BuildListing(visible, mapped, states, enabled)
	if len(l.Groups) != 2 || l.Groups[1].AllEnabled || !l.Groups[1].AnyEnabled ||
		!reflect.DeepEqual(l.Groups[1].ChildLabels, []string{"client_lua", "client_quickjs"}) {
		t.Fatalf("groups with query error = %+v", l.Groups)
	}
	// Two packages with one name are ambiguous.
	dup := buildWin([]*Detail{detail(t, fixtureMoney), detail(t, `{"id":"github.com/Other/LegacyMoney","name":"LegacyMoney",
		"versions":[{"version":"1.0.0","variants":{"client":[{"side":"client","platform":"win-x64","deps":{}}]}}]}`)})
	if st := NewMapper(dup).Map(mods[:1])["LegacyMoney"]; st.Source != SourceAmbiguous {
		t.Fatalf("ambiguous = %+v", st)
	}
	// Update targets follow the instance's game (#320): on the newest game
	// the newest version, on an older game the newest version it supports.
	db := fixtureDB()
	older := []ModInfo{{Name: "LegacyMoney", Version: "0.9.0", Folder: "LegacyMoney"}}
	if st := NewMapper(idx).ForGame("1.26.60.05", db).Map(older)["LegacyMoney"]; st.TargetVersion != "0.9.2" || !st.CanUpdate {
		t.Fatalf("newest game = %+v", st)
	}
	if st := NewMapper(idx).ForGame("1.26.51.01", db).Map(older)["LegacyMoney"]; st.TargetVersion != "0.9.1" || !st.CanUpdate {
		t.Fatalf("older game = %+v", st)
	}
	// Nothing newer runs on the game: no update, and never a downgrade.
	if st := NewMapper(idx).ForGame("1.26.51.01", db).Map(mods[:1])["LegacyMoney"]; st.TargetVersion != "0.9.1" || st.CanUpdate {
		t.Fatalf("up to date on older game = %+v", st)
	}
	newer := []ModInfo{{Name: "LegacyMoney", Version: "0.9.2", Folder: "LegacyMoney"}}
	if st := NewMapper(idx).ForGame("1.26.51.01", db).Map(newer)["LegacyMoney"]; st.CanUpdate {
		t.Fatalf("downgrade offered = %+v", st)
	}
	if st := NewMapper(idx).ForGame("1.21.50.07", db).Map(older)["LegacyMoney"]; st.TargetVersion != "" || st.CanUpdate {
		t.Fatalf("unsupported game = %+v", st)
	}
	l = BuildListing(mods[:1], NewMapper(idx).ForGame("1.26.51.01", db).Map(mods[:1]), states, enabled)
	if len(l.Groups) != 1 || l.Groups[0].TargetVersion != "0.9.1" || l.Groups[0].CanUpdate {
		t.Fatalf("group on older game = %+v", l.Groups)
	}
	// Without the database the target is the catalogue's latest version.
	if st := NewMapper(idx).ForGame("1.26.51.01", nil).Map(older)["LegacyMoney"]; st.TargetVersion != "0.9.2" || !st.CanUpdate {
		t.Fatalf("no db = %+v", st)
	}
	// Without a catalogue nothing maps.
	var none *Mapper
	if st := none.Map(mods[:1])["LegacyMoney"]; st.Source != SourceNone {
		t.Fatalf("nil mapper = %+v", st)
	}
}

func moneyVariant(t *testing.T) Variant {
	p, _ := parseWin(detail(t, fixtureMoney))
	v, _ := p.DefaultVariant()
	return v
}

func TestDecide(t *testing.T) {
	v := moneyVariant(t)
	db := fixtureDB()
	// No LeviLamina: the newest version for the game, with the newest
	// stable LeviLamina that fits.
	p := Decide(PlanInput{Variant: v, GameVersion: "1.26.60.05", DB: db})
	if p.Blocker != "" || p.Version != "0.9.2" || !p.NeedsLoader || p.ReplacesLoader || p.LoaderVersion != "26.60.4" || p.Action != ActionInstall {
		t.Fatalf("fresh = %+v", p)
	}
	// An older game picks an older version.
	p = Decide(PlanInput{Variant: v, GameVersion: "1.26.51.01", DB: db, Loader: InstallState{Installed: true, InstalledVersion: "26.51.1"}})
	if p.Version != "0.9.1" || p.NeedsLoader || !p.LoaderCompatible {
		t.Fatalf("older game = %+v", p)
	}
	// Asking for a version the game cannot run.
	p = Decide(PlanInput{Variant: v, Version: "0.9.2", GameVersion: "1.26.51.01", DB: db})
	if p.Blocker != BlockGameUnsupported || !reflect.DeepEqual(p.SupportedGames, []string{"1.26.60.05"}) {
		t.Fatalf("incompatible = %+v", p)
	}
	// Replacing a LeviLamina that does not fit.
	p = Decide(PlanInput{Variant: v, GameVersion: "1.26.60.05", DB: db,
		Loader: InstallState{Installed: true, InstalledVersion: "26.61.0"}, LoaderVersion: "26.60.0"})
	if !p.ReplacesLoader || p.LoaderVersion != "26.60.0" || !p.LoaderDowngrade {
		t.Fatalf("replace = %+v", p)
	}
	p = Decide(PlanInput{Variant: v, GameVersion: "1.26.60.05", DB: db, LoaderVersion: "9.9.9"})
	if p.Blocker != BlockLoaderVersionInvalid {
		t.Fatalf("bad loader version = %+v", p)
	}
	// Action kinds.
	for _, c := range []struct {
		pkg  InstallState
		want string
	}{
		{InstallState{Installed: true, Explicit: true, InstalledVersion: "0.9.1"}, ActionUpgrade},
		{InstallState{Installed: true, Explicit: true, InstalledVersion: "1.0.0"}, ActionDowngrade},
		{InstallState{Installed: true, Explicit: true, InstalledVersion: "0.9.2"}, ActionReinstall},
		{InstallState{Installed: true, InstalledVersion: "0.9.2"}, ActionPromote},
		{InstallState{Installed: true}, ActionReinstall},
	} {
		p = Decide(PlanInput{Variant: v, GameVersion: "1.26.60.05", DB: db, Pkg: c.pkg,
			Loader: InstallState{Installed: true, InstalledVersion: "26.60.4"}})
		if p.Action != c.want || p.NeedsLoader {
			t.Errorf("pkg %+v: action %s, want %s", c.pkg, p.Action, c.want)
		}
	}
	// Without the database a mod needing LeviLamina cannot be planned.
	if p = Decide(PlanInput{Variant: v, GameVersion: "1.26.60.05"}); p.Blocker != BlockLoaderDBUnavailable {
		t.Fatalf("no db = %+v", p)
	}
	// A failed LeviLamina check blocks rather than reinstalling it.
	if p = Decide(PlanInput{Variant: v, GameVersion: "1.26.60.05", DB: db, Loader: InstallState{Error: "ERR_X"}}); p.Blocker != BlockLoaderCheckFailed {
		t.Fatalf("check failed = %+v", p)
	}
	if p = Decide(PlanInput{Variant: v, Version: "7.0.0", DB: db}); p.Blocker != BlockVersionNotFound {
		t.Fatalf("missing version = %+v", p)
	}
}

func TestDecidePrerelease(t *testing.T) {
	v := Variant{Files: []File{{Version: "0.9.0"}, {Version: "1.0.0-rc.1"}, {Version: "1.0.0"}}}
	// No version asked: the release, not its own pre-release.
	if p := Decide(PlanInput{Variant: v}); p.Version != "1.0.0" || p.Action != ActionInstall {
		t.Fatalf("default = %+v", p)
	}
	// Only pre-releases: the newest of them.
	if p := Decide(PlanInput{Variant: Variant{Files: []File{{Version: "1.0.0-rc.1"}}}}); p.Version != "1.0.0-rc.1" {
		t.Fatalf("pre-release only = %+v", p)
	}
	// The release over its pre-release is an upgrade, the other way a
	// downgrade.
	rc := InstallState{Installed: true, Explicit: true, InstalledVersion: "1.0.0-rc.1"}
	if p := Decide(PlanInput{Variant: v, Version: "1.0.0", Pkg: rc}); p.Action != ActionUpgrade {
		t.Fatalf("rc -> release = %s", p.Action)
	}
	rel := InstallState{Installed: true, Explicit: true, InstalledVersion: "1.0.0"}
	if p := Decide(PlanInput{Variant: v, Version: "1.0.0-rc.1", Pkg: rel}); p.Action != ActionDowngrade {
		t.Fatalf("release -> rc = %s", p.Action)
	}
	if d := comparePlanVersions("1.0", "0.9.5"); d <= 0 {
		t.Fatalf("dotted fallback = %d", d)
	}
}

func TestRanksMatchTheSharedHeatFixture(t *testing.T) {
	// conformance/catalog/heat.json is the fixture every client of the catalogue
	// checks.
	var doc struct {
		Mods []struct {
			ID         string   `json:"id"`
			Stars      float64  `json:"stars"`
			Downloads  *float64 `json:"downloads"`
			Percentile float64  `json:"percentile"`
			Heat       int64    `json:"heat"`
		} `json:"mods"`
	}
	b, err := os.ReadFile(filepath.Join("..", "..", "..", "conformance", "catalog", "heat.json"))
	if err != nil {
		t.Fatal(err)
	}
	if err := json.Unmarshal(b, &doc); err != nil {
		t.Fatal(err)
	}
	stars := make([]float64, len(doc.Mods))
	downloads := make([]float64, len(doc.Mods))
	for i, m := range doc.Mods {
		stars[i] = m.Stars
		if m.Downloads != nil {
			downloads[i] = *m.Downloads
		}
	}
	got := Ranks(stars, downloads)
	for i, m := range doc.Mods {
		if want := (Rank{Percentile: m.Percentile, Heat: m.Heat}); got[i] != want {
			t.Errorf("%s: got %+v, want %+v", m.ID, got[i], want)
		}
	}
	if len(Ranks(nil, nil)) != 0 {
		t.Fatal("no mods, no ranks")
	}
}

func TestIndexStatsMatchTheSharedHeatEdgeFixture(t *testing.T) {
	// conformance/catalog/heat-edge.json: each case is an index.json whose
	// mods are read (prot/lip-catalog.7.scd, "Members") and ranked on their
	// own ("Popularity"); ranks lists, in order, each mod reading leaves in.
	var fixture struct {
		Cases []struct {
			Description string          `json:"description"`
			Mods        json.RawMessage `json:"mods"`
			Ranks       []struct {
				ID         string  `json:"id"`
				K          int     `json:"k"`
				Percentile float64 `json:"percentile"`
				Heat       int64   `json:"heat"`
			} `json:"ranks"`
		} `json:"cases"`
	}
	b, err := os.ReadFile(conformancePath("heat-edge.json"))
	if err != nil {
		t.Fatal(err)
	}
	if err := json.Unmarshal(b, &fixture); err != nil {
		t.Fatal(err)
	}
	if len(fixture.Cases) == 0 {
		t.Fatal("conformance/catalog/heat-edge.json has no cases")
	}
	for _, tc := range fixture.Cases {
		t.Run(tc.Description, func(t *testing.T) {
			var doc indexDoc
			if err := json.Unmarshal([]byte(`{"mods":`+string(tc.Mods)+`}`), &doc); err != nil {
				t.Fatal(err)
			}
			var kept []string
			for _, m := range doc.mods() {
				kept = append(kept, m.ID)
			}
			var want []string
			for _, r := range tc.Ranks {
				want = append(want, r.ID)
			}
			if !reflect.DeepEqual(kept, want) {
				t.Fatalf("mods read = %q, want %q", kept, want)
			}
			stats := doc.stats()
			n := len(tc.Ranks)
			for _, r := range tc.Ranks {
				got, ok := stats[r.ID]
				if !ok {
					t.Fatalf("%q: no stats", r.ID)
				}
				if got.Percentile != r.Percentile || got.Percentile != float64(r.K)/float64(n) || got.Heat != r.Heat {
					t.Errorf("%q: got %+v, want k %d, percentile %v, heat %d", r.ID, got.Rank, r.K, r.Percentile, r.Heat)
				}
			}
		})
	}
}

func TestIndexStatsRankTheWholeIndex(t *testing.T) {
	f := func(v float64) *float64 { return &v }
	doc := indexDoc{}
	add := func(id string, stars float64, downloads *float64) {
		doc.Mods = append(doc.Mods, struct {
			ID          string   `json:"id"`
			Description string   `json:"description"`
			Side        []string `json:"side"`
			Platform    []string `json:"platform"`
			Stars       float64  `json:"stars"`
			Downloads   *float64 `json:"downloads"`
		}{ID: id, Stars: stars, Downloads: downloads})
	}
	add("a", 10, f(100))
	add("b", 1, nil)
	add("", 99, f(999)) // no id: not a mod
	add("c", 5, f(50))
	got := doc.stats()
	if len(got) != 3 || got["a"].Percentile != 0 || got["b"].Downloads != 0 || got["c"].Downloads != 50 {
		t.Fatalf("stats %+v", got)
	}
	if got["b"].Percentile != 2.0/3 || got["c"].Percentile != 1.0/3 {
		t.Fatalf("percentiles %+v", got)
	}
	// A mod whose id equals, ASCII case-insensitively, that of a mod before it
	// is left out before ranking (prot/lip-catalog.7.scd, "Members"); ids are not
	// trimmed, and a negative download count is none.
	add("A", 1000, f(1000))
	add(" a", 0, f(-5))
	got = doc.stats()
	if _, ok := got["A"]; ok || len(got) != 4 {
		t.Fatalf("duplicate ranked: %+v", got)
	}
	if got["a"].Percentile != 0 || got["b"].Percentile != 2.0/4 || got[" a"].Downloads != 0 || got[" a"].Percentile != 3.0/4 {
		t.Fatalf("stats with duplicates %+v", got)
	}
}

func TestSortPopularity(t *testing.T) {
	list := []*Package{
		{Identifier: "a", Percentile: 0.5, Updated: "2024-01-01T00:00:00Z"},
		{Identifier: "b", Percentile: 0.1, Updated: "2023-01-01T00:00:00Z"},
		{Identifier: "c", Percentile: 0.5, Updated: "2025-01-01T00:00:00Z"},
		{Identifier: "D", Percentile: 0.5, Updated: "2025-01-01T00:00:00Z"},
	}
	order := func() []string {
		out := []string{}
		for _, p := range list {
			out = append(out, p.Identifier)
		}
		return out
	}
	sortPackages(list, SortPopularity, nil)
	if got := order(); !reflect.DeepEqual(got, []string{"b", "c", "D", "a"}) {
		t.Fatalf("popularity %v", got)
	}
	sortPackages(list, SortStars, nil)
	if got := order(); !reflect.DeepEqual(got, []string{"b", "c", "D", "a"}) {
		t.Fatalf("stars (an alias of popularity) %v", got)
	}
	list[0].Percentile = 0.9 // b
	sortPackages(list, SortUpdated, nil)
	if got := order(); !reflect.DeepEqual(got, []string{"c", "D", "a", "b"}) {
		t.Fatalf("updated %v", got)
	}
}

func TestDecideClientGame(t *testing.T) {
	db := fixtureDB()
	gameOnly := Variant{Files: []File{
		{Version: "2.0.0", GameRanges: []string{"1.26.60"}},
		{Version: "1.0.0", GameRanges: []string{"1.26.51"}},
	}}
	// A version for the client game alone needs neither LeviLamina nor its
	// database.
	p := Decide(PlanInput{Variant: gameOnly, GameVersion: "1.26.51.01"})
	if p.Blocker != "" || p.Version != "1.0.0" || !p.GameCompatible || p.RequiresLoader || p.NeedsLoader {
		t.Fatalf("game only = %+v", p)
	}
	p = Decide(PlanInput{Variant: gameOnly, Version: "2.0.0", GameVersion: "1.26.51.01"})
	if p.Blocker != BlockGameUnsupported || p.GameCompatible {
		t.Fatalf("game only, other game = %+v", p)
	}
	// A version for both: the game must satisfy both.
	both := Variant{Files: []File{{Version: "1.0.0", LLRanges: []string{">=26.51.0"}, GameRanges: []string{"1.26.60"}}}}
	p = Decide(PlanInput{Variant: both, GameVersion: "1.26.60.05", DB: db})
	if p.Blocker != "" || !p.GameCompatible || !reflect.DeepEqual(p.SupportedGames, []string{"1.26.60.05"}) {
		t.Fatalf("both = %+v", p)
	}
	// LeviLamina 26.51.* runs on 1.26.51.01, but the game range excludes it.
	p = Decide(PlanInput{Variant: both, GameVersion: "1.26.51.01", DB: db})
	if p.Blocker != BlockGameUnsupported || !reflect.DeepEqual(p.SupportedGames, []string{"1.26.60.05"}) {
		t.Fatalf("both, other game = %+v", p)
	}
}

func TestStarsAndDownloadsAreNonNegativeIntegers(t *testing.T) {
	// prot/lip-catalog.7.scd, "Members": a stars or downloads that is
	// negative, has a fraction or is not a number is read as missing; whether
	// a number is an integer depends on its value, not on how it is written.
	for _, tc := range []struct {
		raw  string
		want float64
		ok   bool
	}{
		{`0`, 0, true},
		{`7`, 7, true},
		{`3.0`, 3, true},
		{`1e2`, 100, true},
		{`1E+2`, 100, true},
		{`250e-1`, 25, true},
		{`-0`, 0, true},
		{`2.5`, 0, false},
		{`1e-1`, 0, false},
		{`-1`, 0, false},
		{`-2.5`, 0, false},
		{`1e400`, 0, false},
		{`"5"`, 0, false},
		{`true`, 0, false},
		{`null`, 0, false},
		{`[1]`, 0, false},
		{`{}`, 0, false},
	} {
		got, ok := countMember(json.RawMessage(tc.raw))
		if got != tc.want || ok != tc.ok {
			t.Errorf("countMember(%s) = %v, %v; want %v, %v", tc.raw, got, ok, tc.want, tc.ok)
		}
	}
	if _, ok := countMember(nil); ok {
		t.Error("a missing member is a count")
	}

	var m indexMod
	if err := json.Unmarshal([]byte(`{"id":"a","stars":2.5,"downloads":-3}`), &m); err != nil {
		t.Fatal(err)
	}
	if m.Stars != 0 || m.Downloads != nil {
		t.Fatalf("stars %v, downloads %v: want 0 and none", m.Stars, m.Downloads)
	}
	if err := json.Unmarshal([]byte(`{"id":"a","stars":3.0,"downloads":1e2}`), &m); err != nil {
		t.Fatal(err)
	}
	if m.Stars != 3 || m.Downloads == nil || *m.Downloads != 100 {
		t.Fatalf("stars %v, downloads %v: want 3 and 100", m.Stars, m.Downloads)
	}

	// The file of a mod reads its stars the same way.
	for raw, want := range map[string]float64{`12`: 12, `4.0`: 4, `1.5`: 0, `-4`: 0, `"9"`: 0, `null`: 0} {
		var d Detail
		if err := json.Unmarshal([]byte(`{"id":"github.com/a/b","stars":`+raw+`,"versions":[]}`), &d); err != nil {
			t.Fatalf("stars %s: %v", raw, err)
		}
		if d.Stars != want {
			t.Errorf("detail stars %s = %v, want %v", raw, d.Stars, want)
		}
	}
}

package packagefile

import (
	"os"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/catalog"
	"github.com/LiteLDev/lip/sdk/go/doc"
	"github.com/LiteLDev/lip/sdk/go/semver"
)

// The package file editor: drafts, the text it writes, the ranges it
// offers, and what it checks and predicts.

const commented = `# The package of the tests.
format = 4
id = "github.com/owner/repo" # the repository
version = "1.0.0"
custom = "kept"

# People read this.
[info]
name = "Repo"
extra = 1

[[variants.""]]
side = "server"
platform = "win-x64"
note = "unknown key"

# The dependencies.
[variants."".deps]
"github.com/LiteLDev/LeviLamina" = "1.0.0"

[[variants."".assets]]
type = "self"

[[variants.lua]]
side = "server"
platform = "win-x64"`

func written(t *testing.T, toml string) *doc.Object {
	t.Helper()
	v, err := doc.ParseTOML([]byte(toml))
	if err != nil {
		t.Fatalf("%v\n%s", err, toml)
	}
	return v.(*doc.Object)
}

func file(t *testing.T, toml string) *PackageFileText {
	t.Helper()
	f, err := ParseFileText("lip.toml", []byte(toml))
	if err != nil {
		t.Fatal(err)
	}
	return f
}

func read(t *testing.T, w *doc.Object) *PackageDraft {
	t.Helper()
	d, err := ReadDraft(w)
	if err != nil {
		t.Fatal(err)
	}
	return d
}

func jsonOf(v any) string { return string(doc.MarshalJSONCompact(v)) }

func TestNewIsWhatLipPkgInitWrites(t *testing.T) {
	got := NewDraft("github.com/owner/repo").ToJSON(nil)
	want := `{"format":4,"id":"github.com/owner/repo","version":"0.1.0","variants":{"":[{"side":"server","platform":"win-x64"}]}}`
	if jsonOf(got) != want {
		t.Errorf("got %s", jsonOf(got))
	}
	if msg := CheckDocument(got); msg != "" {
		t.Error(msg)
	}
}

func TestReadThenToJSONIsTheSameValue(t *testing.T) {
	w := written(t, commented)
	got := read(t, w).ToJSON(w)
	if !doc.Equal(w, got) {
		t.Errorf("got %s", jsonOf(got))
	}
}

func TestReadEmbeddedAssetKeepsSrcAndNeedsNoURLs(t *testing.T) {
	toml := `format = 4
id = "example.com/pack"
version = "1.0.0"

[[variants.""]]
side = "server"
platform = "win-x64"
assets = [{ type = "mcworld", src = "content/worlds/w.mcworld" }]`
	d := read(t, written(t, toml))
	assets := d.Variants[0].Entries[0].Assets
	if len(assets) != 1 || assets[0].Src != "content/worlds/w.mcworld" {
		t.Fatalf("assets %+v", assets)
	}
	if p := CheckURLs(assets[0]); p != nil {
		t.Errorf("CheckURLs = %v", p)
	}
	if !doc.Equal(written(t, toml), d.ToJSON(nil)) {
		t.Errorf("got %s", jsonOf(d.ToJSON(nil)))
	}
}

func TestReadKeyOfAnotherTypeFails(t *testing.T) {
	for _, toml := range []string{
		"format = 4\nversion = 1\nid = \"a.b/c\"",
		"format = 5\nid = \"a.b/c\"\nversion = \"1.0.0\"",
		"format = \"4\"\nid = \"a.b/c\"\nversion = \"1.0.0\"",
	} {
		if _, err := ReadDraft(written(t, toml)); err == nil {
			t.Errorf("%q: no error", toml)
		} else if _, ok := err.(*DraftError); !ok {
			t.Errorf("%q: %T", toml, err)
		}
	}
}

func TestToJSONEmptyTablesThatWereThereAreKept(t *testing.T) {
	w := written(t, `format = 4
id = "a.b/c"
version = "1.0.0"

[info]

[[variants.""]]
side = "server"
platform = "win-x64"
hooks = {}`)
	if got := read(t, w).ToJSON(w); !doc.Equal(w, got) {
		t.Errorf("got %s", jsonOf(got))
	}
}

func update(t *testing.T, f *PackageFileText, d *PackageDraft) PackageFileUpdate {
	t.Helper()
	u, err := UpdateFile(f, d)
	if err != nil {
		t.Fatal(err)
	}
	return u
}

func TestUpdateChangedVersionKeepsCommentsAndUnknownKeys(t *testing.T) {
	f := file(t, commented)
	d := read(t, f.Written)
	d.Version = "1.1.0"
	u := update(t, f, d)
	want := strings.Replace(commented, `version = "1.0.0"`, `version = "1.1.0"`, 1)
	if !u.KeepsText || !u.Changed || u.Text != want {
		t.Errorf("got %+v", u)
	}
}

func TestUpdateUnchangedIsTheTextAsItIs(t *testing.T) {
	f := file(t, commented)
	u := update(t, f, read(t, f.Written))
	if u.Changed || u.Text != commented {
		t.Errorf("got %+v", u)
	}
}

// Read, ToJSON and UpdateFile keep every byte of a file whose values did
// not change, and change only the line of the value that did.
func TestRoundTripKeepsUntouchedText(t *testing.T) {
	text := "\ufeff# head\r\nformat = 4\r\nid = 'github.com/a/b'   # id\r\nversion = \"1.0.0\"\r\n\r\n" +
		"[[variants.\"\"]]\r\nside = \"server\"\r\nplatform = \"win-x64\"\r\ndeps = { \"github.com/x/y\" = \"1.*\" }\r\n"
	f, err := ParseFileText("lip.toml", []byte(text))
	if err != nil {
		t.Fatal(err)
	}
	if !f.BOM || *f.Text != strings.TrimPrefix(text, "\ufeff") {
		t.Fatalf("read %+v", f)
	}
	d := read(t, f.Written)
	if u := update(t, f, d); u.Changed || u.Text != *f.Text {
		t.Fatalf("unchanged: %+v", u)
	}
	d.Variants[0].Entries[0].Dependencies[0].Range = "2.*"
	u := update(t, f, d)
	want := strings.Replace(*f.Text, `"1.*"`, `"2.*"`, 1)
	if !u.KeepsText || u.Text != want {
		t.Errorf("got %q, want %q", u.Text, want)
	}
}

func TestUpdateAddedAndRemovedValuesKeepsTheRest(t *testing.T) {
	f := file(t, commented)
	d := read(t, f.Written)
	d.Description = "Does things"
	d.Name = ""
	e := d.Variants[0].Entries[0]
	e.Dependencies = append(e.Dependencies, &DependencyDraft{Package: "github.com/acme/alpha", Range: ">=1.2.0 <1.3.0"})
	e.Assets = append(e.Assets, &AssetDraft{Type: "zip", URLs: []string{"https://example.com/a.zip"}})
	e.Preserve = append(e.Preserve, "config/")
	lin := NewEntryDraft()
	lin.Platform = "linux-x64"
	d.Variants[1].Entries = append(d.Variants[1].Entries, lin)
	client := NewEntryDraft()
	client.Side = "client"
	d.Variants = append(d.Variants, &VariantDraft{Name: "client", Entries: []*EntryDraft{client}})

	u := update(t, f, d)
	if !u.KeepsText {
		t.Fatalf("written whole:\n%s", u.Text)
	}
	for _, s := range []string{"# The package of the tests.", "# The dependencies.", `custom = "kept"`, `note = "unknown key"`} {
		if !strings.Contains(u.Text, s) {
			t.Errorf("lost %q:\n%s", s, u.Text)
		}
	}
	if strings.Contains(u.Text, `name = "Repo"`) {
		t.Errorf("kept the name:\n%s", u.Text)
	}
	if !doc.Equal(d.ToJSON(f.Written), written(t, u.Text)) {
		t.Errorf("reads as %s", jsonOf(written(t, u.Text)))
	}
	if msg := CheckDocument(written(t, u.Text)); msg != "" {
		t.Error(msg)
	}
}

func TestUpdateRemovedEntryAndVariantKeepsTheRest(t *testing.T) {
	f := file(t, commented)
	d := read(t, f.Written)
	d.Variants = d.Variants[:1]
	d.Variants[0].Entries[0].Assets = nil
	d.Variants[0].Entries[0].Dependencies = nil
	u := update(t, f, d)
	if !u.KeepsText || strings.Contains(u.Text, "lua") || strings.Contains(u.Text, "LeviLamina") ||
		!strings.Contains(u.Text, "# The package of the tests.") {
		t.Errorf("got %+v", u)
	}
	if !doc.Equal(d.ToJSON(f.Written), written(t, u.Text)) {
		t.Errorf("reads as %s", jsonOf(written(t, u.Text)))
	}
}

func TestUpdateNewFileIsWrittenWhole(t *testing.T) {
	u := update(t, &PackageFileText{Path: "lip.toml"}, NewDraft("github.com/a/b"))
	whole, _ := doc.MarshalTOML(NewDraft("github.com/a/b").ToJSON(nil))
	if u.Text != string(whole) || !u.KeepsText {
		t.Errorf("got %+v", u)
	}
}

func TestStoreWritesAtomicallyAndSeesChanges(t *testing.T) {
	root := t.TempDir()
	f, err := ReadFile(root)
	if err != nil {
		t.Fatal(err)
	}
	if f.Exists() || !Unchanged(f) {
		t.Fatal("a missing file")
	}
	if err := WriteFile(f, "format = 4\n"); err != nil {
		t.Fatal(err)
	}
	if b, _ := os.ReadFile(f.Path); string(b) != "format = 4\n" {
		t.Errorf("wrote %q", b)
	}
	if _, err := os.Stat(f.Path + ".tmp"); err == nil {
		t.Error("the temporary file is left")
	}
	if Unchanged(f) {
		t.Error("a created file is unchanged")
	}
	now, err := ReadFile(root)
	if err != nil || !Unchanged(now) {
		t.Errorf("%v", err)
	}
}

func TestRangePresetsAreRanges(t *testing.T) {
	for _, c := range []struct {
		preset          RangePreset
		version, range_ string
	}{
		{RangePatch, "1.4.2", "~1.4.2"},
		{RangePatch, "0.4.2-beta.1", "~0.4.2-beta.1"},
		{RangeMinor, "1.4.2", "^1.4.2"},
		{RangeAtLeast, "1.4.2", ">=1.4.2"},
		{RangeExact, "1.4.2", "1.4.2"},
		{RangeAny, "1.4.2", "*"},
	} {
		v := semver.MustParse(c.version)
		if got := c.preset.Of(v); got != c.range_ {
			t.Errorf("%v.Of(%s) = %s", c.preset, c.version, got)
		}
		r, err := semver.ParseVersionRange(c.range_)
		if err != nil || !r.Contains(v) {
			t.Errorf("%s: %v", c.range_, err)
		}
		if p, ok := MatchRangePreset(c.range_, v); !ok || p != c.preset {
			t.Errorf("Match(%s) = %v %v", c.range_, p, ok)
		}
	}
}

func TestRangePresetsPatch(t *testing.T) {
	r := semver.MustParseVersionRange(RangePatch.Of(semver.MustParse("1.4.2")))
	for v, want := range map[string]bool{"1.4.9": true, "1.4.1": false, "1.5.0": false, "1.5.0-rc.1": false} {
		if r.Contains(semver.MustParse(v)) != want {
			t.Errorf("%s: %v", v, !want)
		}
	}
	if v, ok := RangeStart("~1.4.2"); !ok || v.String() != "1.4.2" {
		t.Errorf("Start = %v %v", v, ok)
	}
	version := semver.MustParse("1.4.2")
	if p, ok := MatchRangePreset(">=1.4.2 <1.5.0", version); !ok || p != RangePatch {
		t.Errorf("former spelling: %v %v", p, ok)
	}
	if v, ok := RangeStart(">=1.4.2 <1.5.0"); !ok || v.String() != "1.4.2" {
		t.Errorf("Start = %v %v", v, ok)
	}
}

func kind(p *DraftProblem) string {
	if p == nil {
		return "<nil>"
	}
	return p.Kind.String()
}

func TestChecks(t *testing.T) {
	check := func(name string, p *DraftProblem, want string) {
		t.Helper()
		if kind(p) != want {
			t.Errorf("%s: %s, want %s", name, kind(p), want)
		}
	}
	check("id empty", CheckID(""), "Required")
	check("id", CheckID("not a path"), "NotModulePath")
	check("v1.0.0", CheckVersion("v1.0.0"), "LeadingV")
	check("1.0", CheckVersion("1.0"), "NotVersion")
	check("version empty", CheckVersion(""), "Required")
	check("valid id", CheckID("github.com/owner/repo"), "<nil>")
	check("prerelease", CheckVersion("1.0.0-beta.1"), "<nil>")
	check("template", CheckVersion("{{ x }}"), "<nil>")
	check("range", CheckRange(">=1.0.0 <2.0.0"), "<nil>")
	check("glob", CheckGlob("config/**/*.json"), "<nil>")
	check("dest", CheckDest(&PlaceDraft{Src: "bin/", Dest: "plugins/"}), "<nil>")
	if HasProblems(read(t, written(t, commented))) {
		t.Error("the commented file has problems")
	}
	for _, typ := range []string{"mcpack", "mcaddon", "mcworld"} {
		check(typ, CheckAssetType(typ), "<nil>")
		check(typ+" urls", CheckURLs(&AssetDraft{Type: typ}), "UrlsRequired")
		check(typ+" place", CheckPlaceAllowed(&AssetDraft{Type: typ, Place: []*PlaceDraft{{}}}), "PlaceNotAllowed")
		if AllowsPlace(typ) {
			t.Errorf("%s allows place", typ)
		}
	}
	check(">>1", CheckRange(">>1"), "NotRange")
	check("logo", CheckLogo("http://x"), "NotHttps")
	check("/abs", CheckGlob("/abs"), "NotGlob")
	check("dest file", CheckDest(&PlaceDraft{Src: "a.txt", Dest: "dir/"}), "DestMustBeFile")
	check("src", CheckSrc(&PlaceDraft{Src: "../x"}), "NotPath")
	a, b := NewEntryDraft(), NewEntryDraft()
	check("environment", CheckPlatform(a, []*EntryDraft{a, b}), "DuplicateEnvironment")
	x := &DependencyDraft{Package: "github.com/a/b", Range: "*"}
	y := &DependencyDraft{Package: "github.com/A/B", Range: "*"}
	check("duplicate", CheckDependencyKey(x, []*DependencyDraft{x, y}), "DuplicateDependency")
	check("a@1", CheckDependencyKey(&DependencyDraft{Package: "a@1"}, nil), "NotDependencyKey")
	check("variant", CheckVariantName("Bad", []string{"Bad"}), "NotVariant")
	if CheckDocument(written(t, "format = 4")) == "" {
		t.Error("format = 4 is a package file")
	}

	modpack := &DependencyDraft{Package: "@modpack", Range: "*"}
	check("@modpack", CheckDependencyKey(modpack, []*DependencyDraft{modpack}), "<nil>")
	check("@modpack range", CheckDependencyRange(modpack), "<nil>")
	check("@modpack ^1", CheckDependencyRange(&DependencyDraft{Package: "@modpack", Range: "^1"}), "NotModpackRange")
	check("@foo", CheckDependencyKey(&DependencyDraft{Package: "@foo", Range: "*"}, nil), "<nil>")
	check("@foo range", CheckDependencyRange(&DependencyDraft{Package: "@foo", Range: "anything"}), "<nil>")
	library := &DependencyDraft{Package: "@library", Range: "*"}
	check("@library", CheckDependencyKey(library, []*DependencyDraft{library}), "<nil>")
	check("@library range", CheckDependencyRange(library), "<nil>")
	check("@library 1", CheckDependencyRange(&DependencyDraft{Package: "@library", Range: "1"}), "NotModpackRange")
	check("two @modpack", CheckDependencyKey(modpack, []*DependencyDraft{modpack, {Package: "@modpack"}}), "DuplicateDependency")
}

// prot/lip-package.7.scd, "Dependency kinds": the game is
// github.com/LiteLDev/minecraft, or its legacy alias github.com/LiteLDev/bds,
// with a build "", "windows" or "linux".
func TestChecksGameDependencies(t *testing.T) {
	for key, want := range map[string]string{
		"minecraft":                            "<nil>",
		"github.com/LiteLDev/minecraft":        "<nil>",
		"github.com/LiteLDev/minecraft#client": "NotDependencyKey",
		"minecraft#windows":                    "<nil>",
		"github.com/LiteLDev/minecraft#linux":  "<nil>",
		"bds":                                  "<nil>",
		"bds#windows":                          "<nil>",
		"github.com/LiteLDev/bds#linux":        "<nil>",
		"github.com/LiteLDev/bds#client":       "NotDependencyKey",
	} {
		d := &DependencyDraft{Package: key, Range: "1.21.130"}
		if got := kind(CheckDependencyKey(d, []*DependencyDraft{d})); got != want {
			t.Errorf("%s: %s, want %s", key, got, want)
		}
	}
	m := &DependencyDraft{Package: "minecraft", Range: "*"}
	b := &DependencyDraft{Package: "github.com/LiteLDev/bds", Range: "*"}
	if got := kind(CheckDependencyKey(m, []*DependencyDraft{m, b})); got != "DuplicateDependency" {
		t.Errorf("minecraft and bds: %s", got)
	}
}

func detail(versions ...[2]string) *catalog.Detail {
	d := &catalog.Detail{ID: "github.com/acme/alpha"}
	for _, v := range versions {
		deps := map[string]string{}
		if v[1] != "" {
			deps[catalog.LeviLaminaID] = v[1]
		}
		d.Versions = append(d.Versions, catalog.DetailVersion{
			Version:  v[0],
			Variants: map[string][]catalog.Entry{"": {{Side: "server", Platform: "win-x64", Deps: deps}}},
		})
	}
	return d
}

func TestDependencyChecksFindTheNewestVersionInTheRange(t *testing.T) {
	lookup := LookupDetail(detail([2]string{"1.4.3"}, [2]string{"1.4.2"}, [2]string{"1.5.0"}))
	for _, c := range []struct {
		dep  DependencyDraft
		l    PackageLookup
		want RemoteCheck
	}{
		{DependencyDraft{"github.com/acme/alpha", ">=1.4.2 <1.5.0"}, lookup, RemoteCheck{RemoteValid, RemoteNewestInRange, "1.4.3"}},
		{DependencyDraft{"github.com/acme/alpha", "2.0.0"}, lookup, RemoteCheck{RemoteInvalid, RemoteNoVersionInRange, "1.5.0"}},
		{DependencyDraft{"github.com/acme/alpha#lua", "*"}, lookup, RemoteCheck{RemoteInvalid, RemoteNoVariant, "lua"}},
		{DependencyDraft{"github.com/acme/alpha", "*"}, LookupFailed("offline"), RemoteCheck{RemoteUnknown, RemoteCannotCheck, "offline"}},
	} {
		if got := CheckDependency(&c.dep, c.l); got != c.want {
			t.Errorf("%+v: %+v, want %+v", c.dep, got, c.want)
		}
	}
}

// A tooth.json's client build is a variant of its own ("client",
// "client_lua") of the package, though the catalogue lists it under "" or
// "lua"; a lip.toml version has no such variant.
func TestDependencyChecksClientVariantsOfAToothJSON(t *testing.T) {
	version := func(v string, format int, builds ...[2]string) catalog.DetailVersion {
		dv := catalog.DetailVersion{Version: v, Format: format, Variants: map[string][]catalog.Entry{}}
		for _, b := range builds {
			dv.Variants[b[0]] = append(dv.Variants[b[0]], catalog.Entry{Side: b[1], Platform: "win-x64"})
		}
		return dv
	}
	lookup := LookupDetail(&catalog.Detail{ID: "github.com/acme/alpha", Versions: []catalog.DetailVersion{
		version("2.0.0", 4, [2]string{"", "server"}, [2]string{"", "client"}),
		version("1.1.0", 0, [2]string{"", "server"}, [2]string{"", "client"}, [2]string{"lua", "server"}, [2]string{"lua", "client"}),
		version("1.0.0", 0, [2]string{"", "server"}, [2]string{"client", "client"}),
	}})
	if got := CheckDependency(&DependencyDraft{"github.com/acme/alpha#client", "*"}, lookup); got != (RemoteCheck{RemoteValid, RemoteNewestInRange, "1.1.0"}) {
		t.Errorf("client: %+v", got)
	}
	var versions []string
	for _, v := range lookup.VersionsOf("client") {
		versions = append(versions, v.String())
	}
	if strings.Join(versions, " ") != "1.1.0 1.0.0" {
		t.Errorf("VersionsOf(client) = %v", versions)
	}
	if got := CheckDependency(&DependencyDraft{"github.com/acme/alpha#client_lua", "*"}, lookup); got != (RemoteCheck{RemoteValid, RemoteNewestInRange, "1.1.0"}) {
		t.Errorf("client_lua: %+v", got)
	}
	if got := CheckDependency(&DependencyDraft{"github.com/acme/alpha#client_other", "*"}, lookup); got != (RemoteCheck{RemoteInvalid, RemoteNoVariant, "client_other"}) {
		t.Errorf("client_other: %+v", got)
	}
}

func TestInstallPredictionUsesTheGameAndTheLoader(t *testing.T) {
	game := semver.MustParse("1.21.50")
	loader := semver.MustParse("1.1.0")
	alpha := LookupDetail(detail([2]string{"1.4.3", "1.2.*"}, [2]string{"1.4.2", "1.1.*"}))

	fits := PredictDependency(&DependencyDraft{"github.com/acme/alpha", ">=1.4.2 <1.5.0"}, game, &loader, alpha, nil)
	noLoader := PredictDependency(&DependencyDraft{"github.com/acme/alpha", ">=1.4.2 <1.5.0"}, game, nil, alpha, nil)
	bds := PredictDependency(&DependencyDraft{"github.com/LiteLDev/bds", "1.21.40"}, game, &loader, LookupVersions(nil), nil)
	minecraft := PredictDependency(&DependencyDraft{"minecraft", "1.21.50"}, game, &loader, LookupVersions(nil), nil)
	levilamina := PredictDependency(&DependencyDraft{catalog.LeviLaminaID, "1.*"}, game, &loader, LookupVersions(nil), nil)
	unlisted := PredictDependency(&DependencyDraft{"github.com/x/y", "1.*"}, game, &loader,
		LookupVersions([]semver.Version{semver.MustParse("1.0.0")}), nil)

	if fits.Reason != ReasonWouldInstall || fits.Detail != "1.4.2" {
		t.Errorf("fits: %+v", fits)
	}
	if noLoader.Outcome != PredictFails || noLoader.Reason != ReasonNoVersionFits {
		t.Errorf("no loader: %+v", noLoader)
	}
	if bds.Reason != ReasonGameOutOfRange {
		t.Errorf("bds: %+v", bds)
	}
	if minecraft.Reason != ReasonGameInRange {
		t.Errorf("minecraft: %+v", minecraft)
	}
	if levilamina.Reason != ReasonLoaderInRange {
		t.Errorf("LeviLamina: %+v", levilamina)
	}
	if unlisted.Outcome != PredictUnknown {
		t.Errorf("unlisted: %+v", unlisted)
	}
	if p := PredictSelf(NewDraft("github.com/a/b"), ""); p.Reason != ReasonHasEntry {
		t.Errorf("self: %+v", p)
	}
	if p := PredictSelf(NewDraft("github.com/a/b"), "lua"); p.Reason != ReasonNoEntry {
		t.Errorf("self lua: %+v", p)
	}
}

func TestHasProblemsAllowsMcmodsOfModpack(t *testing.T) {
	d := NewDraft("github.com/a/b")
	e := d.Variants[0].Entries[0]
	mcmod := func() *AssetDraft {
		return &AssetDraft{Type: "mcmod", URLs: []string{"https://example.com/a.zip"}}
	}
	e.Assets = []*AssetDraft{mcmod(), mcmod()}
	if !HasProblems(d) {
		t.Fatal("two mcmod assets outside a modpack must be a problem")
	}
	e.Dependencies = []*DependencyDraft{{Package: "@modpack", Range: "*"}}
	if HasProblems(d) {
		t.Fatal("a modpack may have several mcmod assets")
	}
}

func TestEscapeBlockIsTemplate(t *testing.T) {
	if !IsTemplate("{%{https://example.com/a.zip}%}") || IsTemplate("https://example.com") {
		t.Fatal("IsTemplate")
	}
	if p := CheckURL("{%{https://example.com/a.zip}%}"); p != nil {
		t.Fatalf("CheckURL: %v", p)
	}
	if NewEntryDraft().Hook(len(HookNames)) != nil || NewEntryDraft().Hook(3) == nil {
		t.Fatal("Hook")
	}
}

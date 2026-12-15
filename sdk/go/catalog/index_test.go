package catalog

import (
	"encoding/json"
	"path/filepath"
	"reflect"
	"strings"
	"testing"
	"time"

	"github.com/LiteLDev/lip/sdk/go/engine"
	"github.com/LiteLDev/lip/sdk/go/ref"
)

func TestParsePackage(t *testing.T) {
	p, ok := parseWin(detail(t, fixtureHolo))
	if !ok {
		t.Fatal("LHolo has a client variant")
	}
	if p.Identifier != "github.com/MarmieQi/LHolo" || p.Author != "MarmieQi" || p.Owner != "MarmieQi" || p.ProjectURL != "https://github.com/MarmieQi/LHolo" {
		t.Fatalf("identity = %q %q %q", p.Identifier, p.Author, p.ProjectURL)
	}
	if !reflect.DeepEqual(p.Versions, []string{"26.61.0-beta.1", "26.60.0", "26.51.10"}) {
		t.Fatalf("versions = %v", p.Versions)
	}
	if p.LatestVersion() != "26.60.0" {
		t.Fatalf("latest = %q, want the first stable", p.LatestVersion())
	}
	if !reflect.DeepEqual(p.LLRanges, []string{"26.61.*", "26.60.*", "26.51.*"}) {
		t.Fatalf("ranges = %v", p.LLRanges)
	}
	if p.Stars != 30 || p.AvatarURL != "https://example.com/icon.png" || p.License != "GPL-3.0" || p.LicenseFamily != LicenseCopyleft {
		t.Fatalf("info = %+v", p)
	}
	// A detail read without the index has no counts and ranks last.
	if p.Downloads != 0 || p.Heat != 0 || p.Percentile != 1 {
		t.Fatalf("stats = %v %v %v", p.Downloads, p.Heat, p.Percentile)
	}
	if !p.Files[0].Prerelease || p.Files[1].Prerelease {
		t.Fatalf("pre-releases = %+v", p.Files)
	}
	if !reflect.DeepEqual(p.Deps, map[string]string{"github.com/LiteLDev/LeviLamina": "26.61.*"}) {
		t.Fatalf("deps = %v", p.Deps)
	}
	v, ok := p.DefaultVariant()
	// (a tooth.json's "client", folded into "")
	if !ok || v.PackageIdentifier != "github.com/MarmieQi/LHolo" {
		t.Fatalf("default variant = %+v", v)
	}
	if _, ok := parseWin(detail(t, fixtureServerOnly)); ok {
		t.Fatal("a package without a client entry is dropped")
	}
	if _, ok = ParsePackageFor(detail(t, fixtureHolo), DefaultSide, "android-arm64"); ok {
		t.Fatal("a package without an entry for the platform is dropped")
	}
	lse, ok := parseWin(detail(t, fixtureLSE))
	if !ok || lse.Stars != 120 {
		t.Fatalf("LSE = %+v %v", lse, ok)
	}
	var keys []string
	for _, v := range lse.Variants {
		keys = append(keys, v.Key)
	}
	if !reflect.DeepEqual(keys, []string{"", "lua", "quickjs"}) {
		t.Fatalf("variant order = %v (only variants with a client entry)", keys)
	}
	// Each PackageIdentifier is a package argument: "<id>#<key>", the bare
	// "<id>" for the default variant.
	for _, v := range lse.Variants {
		want := lse.Identifier
		if v.Key != "" {
			want += "#" + v.Key
		}
		if v.PackageIdentifier != want {
			t.Errorf("variant %q: PackageIdentifier = %q, want %q", v.Key, v.PackageIdentifier, want)
		}
		if _, err := ref.ParsePackageArgument(v.PackageIdentifier, t.TempDir()); err != nil {
			t.Errorf("variant %q: %q is not a package argument: %v", v.Key, v.PackageIdentifier, err)
		}
	}
	if len(lse.Files) != 1 || len(lse.Files[0].LLRanges) != 0 || len(lse.Files[0].OtherDependencies) != 2 {
		t.Fatalf("client files = %+v", lse.Files)
	}
	// The default variant "" holds the client build of LegacyMoney.
	money, _ := parseWin(detail(t, fixtureMoney))
	if v, _ := money.DefaultVariant(); v.Key != "" || v.PackageIdentifier != "github.com/LiteLDev/LegacyMoney" {
		t.Fatalf("money default = %+v", v)
	}
	if v, ok := money.FindVariant(""); !ok || !reflect.DeepEqual(v.Versions, []string{"0.9.2", "0.9.1"}) {
		t.Fatalf("money \"\" = %+v %v", v, ok)
	}
}

func TestVariantChoice(t *testing.T) {
	both := map[string][]Entry{
		"":       {{Side: SideServer, Platform: "win-x64"}, {Side: SideClient, Platform: "win-x64"}},
		"client": {{Side: SideClient, Platform: "win-x64"}},
		"zeta":   {{Side: SideClient, Platform: "win-x64"}},
		"alpha":  {{Side: SideClient, Platform: "linux-x64"}},
	}
	if got := QualifyingVariants(both, SideClient, "win-x64"); !reflect.DeepEqual(got, []string{"client", "", "zeta"}) {
		t.Fatalf("qualifying = %q", got)
	}
	if v, _ := PreferredVariant(both, SideServer, "win-x64"); v != "" {
		t.Fatalf("server = %q", v)
	}
	if v, _ := PreferredVariant(both, SideClient, "linux-x64"); v != "alpha" {
		t.Fatalf("linux = %q", v)
	}
	if _, ok := PreferredVariant(both, SideClient, "android-arm64"); ok {
		t.Fatal("no variant for android")
	}
	d := detail(t, fixtureHolo)
	if v, ok := ChooseVariant(d, "26.60.0", SideClient, "win-x64"); !ok || v != "" {
		t.Fatalf("choose = %q %v", v, ok)
	}
	if _, ok := ChooseVariant(d, "", SideServer, "win-x64"); ok {
		t.Fatal("LHolo has no server variant")
	}
}

// The shared fixture's details: rule A2 as the site applies it (its
// latest.variant is the server's choice) and for the launcher.
func TestSharedDetails(t *testing.T) {
	arke := sharedDetail(t, "github.com/LiteLDev/Arke")
	if v, ok := ChooseVariant(arke, "", SideClient, "win-x64"); !ok || v != "" {
		t.Fatalf("Arke client = %q %v", v, ok)
	}
	p, ok := parseWin(arke)
	if !ok || p.PreferredVariant != "" || p.Owner != "LiteLDev" || p.LicenseFamily != LicenseNone || p.License != "" {
		t.Fatalf("Arke = %+v %v", p, ok)
	}
	if !reflect.DeepEqual(p.Deps, map[string]string{"github.com/LiteLDev/LeviLamina": ">26.60.8 <26.61.0"}) {
		t.Fatalf("Arke deps = %v", p.Deps)
	}
	if !reflect.DeepEqual(p.GameVersions, []string{"1.26.60"}) || !reflect.DeepEqual(p.Side, []string{"client"}) {
		t.Fatalf("Arke facets = %v %v", p.GameVersions, p.Side)
	}

	lse := sharedDetail(t, "github.com/LiteLDev/LegacyScriptEngine")
	if v, _ := ChooseVariant(lse, "", SideServer, ""); v != "" {
		t.Fatalf("LSE server = %q, the site's latest.variant is \"\"", v)
	}
	if got := QualifyingVariants(lse.Versions[0].Variants, SideClient, "win-x64"); !reflect.DeepEqual(got,
		[]string{"", "lua", "nodejs", "python", "quickjs"}) {
		t.Fatalf("LSE client variants = %q", got)
	}
	if got := selfVariantAliases(lse, lse.ID); !reflect.DeepEqual(got, []string{"client_lua", "client_quickjs", "lua", "quickjs"}) {
		t.Fatalf("LSE aliases = %q", got)
	}
	lp, ok := parseWin(lse)
	if !ok || lp.PreferredVariant != "" || lp.Versions[0] != "0.23.4" || !reflect.DeepEqual(lp.LLRanges[:1], []string{">26.60.6 <26.61.0"}) {
		t.Fatalf("LSE = %+v %v", lp, ok)
	}
	if _, self := lp.Deps["github.com/LiteLDev/LegacyScriptEngine"]; self {
		t.Fatal("a package's deps leave itself out")
	}
	if lp.Deps["github.com/LiteLDev/LegacyMoney"] != "0.23.*" {
		t.Fatalf("LSE deps = %v", lp.Deps)
	}

	// PLand's latest versions run on the server only, but its versions up to
	// 0.10.0 have client entries: some version is enough.
	pland := sharedDetail(t, "github.com/IceBlcokMC/PLand")
	if pp, ok := parseWin(pland); !ok || pp.Versions[0] != "0.10.0" {
		t.Fatalf("PLand = %+v %v, want its client versions up to 0.10.0", pp, ok)
	}
	if v, _ := ChooseVariant(pland, "", SideServer, "win-x64"); v != "" {
		t.Fatalf("PLand server = %q", v)
	}

	// LSE_Waila (read from a tooth.json) has the client build of its
	// versions in "", where the catalogue folded its "client".
	idx := buildWin([]*Detail{arke, lse, pland, sharedDetail(t, "github.com/ZMBlocks/LSE_Waila")})
	if len(idx.Packages) != 4 || idx.Packages[0].Name != "Arke" || idx.Packages[1].Order != 1 ||
		idx.Packages[2].Name != "PLand" || idx.Packages[3].Identifier != "github.com/ZMBlocks/LSE_Waila" ||
		idx.Packages[3].PreferredVariant != "" {
		t.Fatalf("packages = %d", len(idx.Packages))
	}
	if len(idx.SelfVariants) != 1 || idx.SelfVariants[0].Identifier != "github.com/LiteLDev/LegacyScriptEngine" {
		t.Fatalf("self variants = %+v", idx.SelfVariants)
	}
}

// A document without an id is not a package.
func TestDetailWithoutID(t *testing.T) {
	var d Detail
	err := json.Unmarshal([]byte(`{"name":"b","versions":[{"version":"1.0.0","variants":{"":[{"side":"client","platform":"win-x64"}]}}]}`), &d)
	if err != nil {
		t.Fatal(err)
	}
	if _, ok := parseWin(&d); ok {
		t.Fatal("a detail without an id accepted")
	}
}

func TestBuildIndexAndFind(t *testing.T) {
	idx := fixtureIndex(t)
	if len(idx.Packages) != 4 {
		t.Fatalf("packages = %d, want 4 (server-only dropped)", len(idx.Packages))
	}
	if idx.Packages[0].Name != "LegacyMoney" || idx.Packages[1].Name != "LHolo" || idx.Packages[2].Order != 2 {
		t.Fatal("packages keep the order of the details (the index's)")
	}
	if len(idx.SelfVariants) != 1 || !reflect.DeepEqual(idx.SelfVariants[0].Aliases, []string{"client_lua", "client_quickjs", "lua"}) {
		t.Fatalf("self variants = %+v", idx.SelfVariants)
	}
	for _, q := range []string{"github.com/LiteLDev/LegacyMoney", "github.com/LiteLDev/LegacyMoney#client",
		"GITHUB.COM/liteldev/legacymoney", "LiteLDev/LegacyMoney", "https://github.com/LiteLDev/LegacyMoney"} {
		if p, ok := idx.Find(q); !ok || p.Name != "LegacyMoney" {
			t.Errorf("Find(%q) = %v, %v", q, p, ok)
		}
	}
	if _, ok := idx.Find("nobody/nothing"); ok {
		t.Error("Find of an unknown package succeeded")
	}
}

func TestLookupKeyAndReference(t *testing.T) {
	cases := map[string]string{
		"LiteLDev/Foo":                          "github.com/liteldev/foo",
		"github.com/LiteLDev/Foo#client":        "github.com/liteldev/foo",
		"https://github.com/liteldev/foo@1.0.0": "github.com/liteldev/foo",
		"gitee.com/a/b":                         "gitee.com/a/b",
	}
	for in, want := range cases {
		if got := LookupKey(in); got != want {
			t.Errorf("LookupKey(%q) = %q, want %q", in, got, want)
		}
	}
	r, ok := ParseReference("LiteLDev/LegacyMoney#client@0.9.2")
	if !ok || r.ID != "github.com/LiteLDev/LegacyMoney" || r.Variant != "client" || !r.HasVariant || r.Version != "0.9.2" {
		t.Fatalf("ParseReference = %+v %v", r, ok)
	}
	r, ok = ParseReference("LiteLDev/LegacyMoney#")
	if !ok || r.Variant != "" || !r.HasVariant {
		t.Fatalf("ParseReference(#) = %+v %v", r, ok)
	}
	r, ok = ParseReference("https://github.com/LiteLDev/LegacyMoney/")
	if !ok || r.ID != "github.com/LiteLDev/LegacyMoney" || r.Version != "" || r.HasVariant {
		t.Fatalf("ParseReference(url) = %+v %v", r, ok)
	}
	for _, bad := range []string{"", "LegacyMoney", "a/b/c/d", "C:\\mods\\x"} {
		if _, ok := ParseReference(bad); ok {
			t.Errorf("ParseReference(%q) accepted", bad)
		}
	}
	if !IsLeviLamina("github.com/LiteLDev/LeviLamina#client") || !IsLeviLamina("liteldev/levilamina") || IsLeviLamina("LiteLDev/LegacyMoney") {
		t.Error("IsLeviLamina")
	}
	if u := DetailURL(DefaultBaseURL, "github.com/a b/c#client"); u != "https://levimc.org/api/v5/mods/github.com/a%20b/c/index.json" {
		t.Errorf("DetailURL = %q", u)
	}
	if u := OwnerURL("LiteLDev"); u != "https://github.com/LiteLDev" {
		t.Errorf("OwnerURL = %q", u)
	}
}

func TestModpackVirtualDependency(t *testing.T) {
	var d Detail
	err := json.Unmarshal([]byte(`{"id":"github.com/a/pack","name":"pack","versions":[
		{"version":"2.0.0","variants":{"":[{"side":"client","platform":"win-x64",
			"deps":{"@modpack":"*","github.com/LiteLDev/LeviLamina":"1.2.*","github.com/a/b":"^1.0.0"}}]}},
		{"version":"1.0.0","variants":{"":[{"side":"client","platform":"win-x64",
			"deps":{"github.com/LiteLDev/LeviLamina":"1.1.*"}}]}}]}`), &d)
	if err != nil {
		t.Fatal(err)
	}
	if _, ok := d.CatalogDeps["@modpack"]; ok {
		t.Fatalf("catalog deps = %v: a virtual dependency names no package", d.CatalogDeps)
	}
	p, ok := parseWin(&d)
	if !ok || len(p.Files) != 2 {
		t.Fatalf("package = %+v %v", p, ok)
	}
	if !p.Files[0].Modpack || p.Files[1].Modpack {
		t.Fatalf("modpack = %v %v", p.Files[0].Modpack, p.Files[1].Modpack)
	}
	if _, ok := p.Files[0].Dependencies["@modpack"]; ok {
		t.Fatalf("dependencies = %v", p.Files[0].Dependencies)
	}
	if !reflect.DeepEqual(p.Files[0].OtherDependencies, map[string]string{"github.com/a/b": "^1.0.0"}) {
		t.Fatalf("other dependencies = %v", p.Files[0].OtherDependencies)
	}
}

func TestClientGameDependency(t *testing.T) {
	var d Detail
	err := json.Unmarshal([]byte(`{"id":"github.com/a/pack","name":"pack","versions":[
		{"version":"2.0.0","variants":{"":[{"side":"client","platform":"win-x64",
			"deps":{"@modpack":"*","GitHub.com/LiteLDev/Minecraft":"1.21.130","github.com/a/b":"^1.0.0"}}]}},
		{"version":"1.0.0","variants":{"":[{"side":"client","platform":"win-x64",
			"deps":{"@modpack":"*","github.com/LiteLDev/minecraft":">=1.21.120 <1.21.130","github.com/LiteLDev/LeviLamina":"1.6.*"}}]}}]}`), &d)
	if err != nil {
		t.Fatal(err)
	}
	p, ok := parseWin(&d)
	if !ok || len(p.Files) != 2 {
		t.Fatalf("package = %+v %v", p, ok)
	}
	if !reflect.DeepEqual(p.Files[0].GameRanges, []string{"1.21.130"}) || len(p.Files[0].LLRanges) != 0 {
		t.Fatalf("2.0.0: game ranges %v, LeviLamina ranges %v", p.Files[0].GameRanges, p.Files[0].LLRanges)
	}
	if !reflect.DeepEqual(p.Files[0].OtherDependencies, map[string]string{"github.com/a/b": "^1.0.0"}) {
		t.Fatalf("other dependencies = %v: the client game is no package to install", p.Files[0].OtherDependencies)
	}
	if !reflect.DeepEqual(p.Files[1].GameRanges, []string{">=1.21.120 <1.21.130"}) ||
		!reflect.DeepEqual(p.Files[1].LLRanges, []string{"1.6.*"}) || len(p.Files[1].OtherDependencies) != 0 {
		t.Fatalf("1.0.0 = %+v", p.Files[1])
	}
}

func TestModpackGameDependency(t *testing.T) {
	// A package for both sides: only the client entry is read, and its game
	// dependency names no package of the catalogue.
	var d Detail
	err := json.Unmarshal([]byte(`{"id":"github.com/a/pack","name":"pack","versions":[
		{"version":"2.0.0","variants":{"":[
			{"side":"server","platform":"win-x64",
				"deps":{"github.com/LiteLDev/bds":"1.21.130","github.com/LiteLDev/LeviLamina":"1.7.0"}},
			{"side":"client","platform":"win-x64",
				"deps":{"@modpack":"*","github.com/LiteLDev/minecraft":"1.21.130","github.com/LiteLDev/LeviLamina#client":"1.7.0"}}]}}]}`), &d)
	if err != nil {
		t.Fatal(err)
	}
	client := d.Versions[0].Variants[""][1]
	if client.Game != "1.21.130" || !client.Modpack || !reflect.DeepEqual(client.Deps, map[string]string{"github.com/LiteLDev/LeviLamina#client": "1.7.0"}) {
		t.Fatalf("client entry %+v", client)
	}
	p, ok := parseWin(&d)
	if !ok || len(p.Files) != 1 {
		t.Fatalf("package = %+v %v", p, ok)
	}
	for k := range p.Files[0].Dependencies {
		if strings.EqualFold(k, "github.com/LiteLDev/minecraft") || strings.EqualFold(k, "github.com/LiteLDev/bds") {
			t.Fatalf("dependencies = %v", p.Files[0].Dependencies)
		}
	}
	if !p.Files[0].Modpack || !reflect.DeepEqual(p.Files[0].LLRanges, []string{"1.7.0"}) {
		t.Fatalf("file %+v", p.Files[0])
	}
}

// A Client offers the packages of its own side and platform; without them it
// is the default side and DefaultPlatform, that of this process.
func TestClientTarget(t *testing.T) {
	if side, platform := (&Client{}).Target(); side != SideClient || platform != engine.CurrentPlatform() ||
		platform != DefaultPlatform() {
		t.Fatalf("default target = %q %q", side, platform)
	}
	holo, server := detail(t, fixtureHolo), detail(t, fixtureServerOnly)
	if _, ok := (&Client{Platform: testPlatform}).ParsePackage(holo); !ok {
		t.Fatal("the client offers a client package of its platform")
	}
	// ParsePackage and Build use DefaultPlatform.
	_, want := ParsePackageFor(holo, DefaultSide, engine.CurrentPlatform())
	if _, got := ParsePackage(holo); got != want {
		t.Fatalf("ParsePackage on %s = %v, want %v", engine.CurrentPlatform(), got, want)
	}
	if got := len(Build([]*Detail{holo}).Packages) == 1; got != want {
		t.Fatalf("Build on %s keeps the package: %v, want %v", engine.CurrentPlatform(), got, want)
	}
	android := &Client{Platform: "android-arm64"}
	if _, ok := android.ParsePackage(holo); ok {
		t.Fatal("a package without an entry for the client's platform is dropped")
	}
	if idx := android.Build([]*Detail{holo, server}); len(idx.Packages) != 0 {
		t.Fatalf("android index = %+v", idx.Packages)
	}
	srv := &Client{Side: SideServer, Platform: "win-x64"}
	if _, ok := srv.ParsePackage(holo); ok {
		t.Fatal("a package without a server entry is dropped for the server")
	}
	idx := srv.Build([]*Detail{holo, server})
	if len(idx.Packages) != 1 || idx.Packages[0].Identifier != "github.com/ShrBox/BackupHelper" {
		t.Fatalf("server index = %+v", idx.Packages)
	}
}

// A server is never offered the variant "client" of a version read from a
// tooth.json, which keeps the client build there, even with a server entry
// (protocol/lip-catalog.md, "Offered variants"): FuckNetherHeight's
// versions; one of format 4 is (Lamium has none with a server entry).
func TestServerVariantsLeaveLegacyClientOut(t *testing.T) {
	d := conformanceDetail(t, "mods/github.com/GroupMountain/FuckNetherHeight/index.json")
	if d.Latest == nil || d.Latest.Variant != "client" {
		t.Fatalf("latest = %+v", d.Latest)
	}
	p, ok := ParsePackageFor(d, SideServer, "win-x64")
	if !ok || p.PreferredVariant != "" || len(p.Variants) != 1 || p.Variants[0].Key != "" {
		t.Fatalf("server package = %+v %v", p, ok)
	}
	if v, ok := ChooseVariant(d, "0.20.0", SideServer, "win-x64"); !ok || v != "" {
		t.Fatalf("0.20.0 = %q %v", v, ok)
	}
	four := DetailVersion{Version: "1.0.0", Format: 4, VariantOrder: []string{"zeta", "client", ""},
		Variants: map[string][]Entry{"": {{Side: SideServer}}, "client": {{Side: SideServer}}, "zeta": {{Side: SideServer}}}}
	if got := OfferedVariants(four, SideServer, ""); !reflect.DeepEqual(got, []string{"", "zeta", "client"}) {
		t.Fatalf("format 4 = %q (\"\", then the document's order)", got)
	}
	four.Format = 0
	if got := OfferedVariants(four, SideServer, ""); !reflect.DeepEqual(got, []string{"", "zeta"}) {
		t.Fatalf("tooth.json = %q", got)
	}
	if got := OfferedVariants(DetailVersion{Version: "1.0.0"}, SideServer, ""); !reflect.DeepEqual(got, []string{""}) {
		t.Fatalf("without variants = %q", got)
	}
}

// The order of a version's variants is the document's, and the Cache keeps
// it, though its own JSON sorts the keys of a map.
func TestVariantOrder(t *testing.T) {
	d := detail(t, `{"id":"github.com/a/b","versions":[{"version":"1.0.0","variants":{
		"zeta":[{"side":"server","platform":"win-x64"}],"":[{"side":"server","platform":"win-x64"}],"alpha":[{"side":"server","platform":"win-x64"}]}}]}`)
	want := []string{"", "zeta", "alpha"}
	if got := OfferedVariants(d.Versions[0], SideServer, "win-x64"); !reflect.DeepEqual(got, want) {
		t.Fatalf("offered = %q, want %q", got, want)
	}
	cache := Cache{Path: filepath.Join(t.TempDir(), "catalog.json")}
	if err := cache.Save([]*Detail{d}, time.Now()); err != nil {
		t.Fatal(err)
	}
	loaded, _, err := cache.Load()
	if err != nil || len(loaded) != 1 {
		t.Fatalf("cache = %v, %v", loaded, err)
	}
	if got := OfferedVariants(loaded[0].Versions[0], SideServer, "win-x64"); !reflect.DeepEqual(got, want) {
		t.Fatalf("cached offered = %q, want %q", got, want)
	}
}

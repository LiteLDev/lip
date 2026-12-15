package catalog

import (
	"encoding/json"
	"os"
	"path/filepath"
	"strings"
	"testing"
)

// The fixtures are for Windows x64, the launcher's platform; tests run on
// any platform, so they parse and build for it (testPlatform) rather than for
// DefaultPlatform.
const testPlatform = "win-x64"

// parseWin is ParsePackage for DefaultSide and testPlatform.
func parseWin(d *Detail) (*Package, bool) { return ParsePackageFor(d, DefaultSide, testPlatform) }

// buildWin is Build for DefaultSide and testPlatform.
func buildWin(details []*Detail) *Index { return BuildFor(details, DefaultSide, testPlatform) }

// Catalogue documents shaped like levimc.org/api/v5/mods/<id>/index.json:
// the legacy client variants of their tooth.json versions (no "format")
// folded, as the catalogue serves them.
const (
	fixtureHolo = `{
  "id": "github.com/MarmieQi/LHolo", "name": "LHolo", "description": "Schematic mod", "owner": "MarmieQi",
  "logo": "https://example.com/icon.png", "stars": 30, "updated": "2026-11-04T10:02:50Z",
  "tags": ["platform:levilamina", "type:mod"], "license": "GPL-3.0",
  "side": ["client"], "platform": ["win-x64"], "games": {"client": ["1.26.60", "1.26.51"]}, "kinds": ["mod"],
  "versions": [
    {"version": "26.61.0-beta.1", "prerelease": true, "variants": {"": [{"side": "client", "platform": "win-x64", "deps": {"github.com/LiteLDev/LeviLamina#client": "26.61.*"}}]}},
    {"version": "26.60.0", "variants": {"": [{"side": "client", "platform": "win-x64", "deps": {"github.com/LiteLDev/LeviLamina#client": "26.60.*"}}]}},
    {"version": "26.51.10", "variants": {"": [{"side": "client", "platform": "win-x64", "deps": {"github.com/LiteLDev/LeviLamina#client": "26.51.*"}}]}}
  ],
  "readmes": [{"file": "README.md", "lang": "en", "text": "# LHolo"}]
}`
	fixtureServerOnly = `{
  "id": "github.com/ShrBox/BackupHelper", "name": "BackupHelper", "owner": "ShrBox", "stars": 3,
  "side": ["server"], "platform": ["win-x64"],
  "versions": [{"version": "1.0.0", "variants": {"": [{"side": "server", "platform": "win-x64", "deps": {"github.com/LiteLDev/LeviLamina": "1.x"}}]}}]
}`
	fixtureLSE = `{
  "id": "github.com/LiteLDev/LegacyScriptEngine", "name": "LegacyScriptEngine", "owner": "LiteLDev", "stars": 120,
  "side": ["server", "client"], "platform": ["win-x64"],
  "versions": [
    {"version": "0.9.0", "variants": {
      "": [{"side": "server", "platform": "win-x64", "deps": {"github.com/LiteLDev/LegacyScriptEngine#lua": "0.9.0", "github.com/LiteLDev/LeviLamina": ">=26.60.0 <26.61.0"}},
        {"side": "client", "platform": "win-x64", "deps": {"github.com/LiteLDev/LegacyScriptEngine#client_lua": "0.9.0", "github.com/LiteLDev/LegacyScriptEngine#client_quickjs": "0.9.0"}}],
      "lua": [{"side": "server", "platform": "win-x64", "deps": {"github.com/LiteLDev/LeviLamina": ">=26.60.0 <26.61.0"}},
        {"side": "client", "platform": "win-x64", "deps": {"github.com/LiteLDev/LeviLamina#client": ">=26.60.0 <26.61.0"}}],
      "quickjs": [{"side": "client", "platform": "win-x64", "deps": {"github.com/LiteLDev/LeviLamina#client": ">=26.60.0 <26.61.0"}}]
    }}
  ]
}`
	fixtureMoney = `{
  "id": "github.com/LiteLDev/LegacyMoney", "name": "LegacyMoney", "owner": "LiteLDev", "stars": 50, "updated": "2026-01-01T00:00:00Z",
  "description": "Economy for servers and clients", "tags": ["economy"], "side": ["server", "client"], "platform": ["win-x64"],
  "games": {"server": ["1.26.60"], "client": ["1.26.60", "1.26.51"]}, "kinds": ["mod"],
  "versions": [
    {"version": "0.9.2", "variants": {"": [{"side": "server", "platform": "win-x64", "deps": {"github.com/LiteLDev/LeviLamina": "26.60.*"}}, {"side": "client", "platform": "win-x64", "deps": {"github.com/LiteLDev/LeviLamina#client": "26.60.*"}}]}},
    {"version": "0.9.1", "variants": {"": [{"side": "client", "platform": "win-x64", "deps": {"github.com/LiteLDev/LeviLamina#client": "26.51.*"}}]}}
  ]
}`
	fixtureCrash = `{
  "id": "github.com/LiteLDev/CrashLogger", "name": "CrashLogger", "owner": "LiteLDev", "stars": 99,
  "versions": [{"version": "1.4.0", "variants": {"": [{"side": "client", "platform": "win-x64", "deps": {}}]}}]
}`
)

func detail(t *testing.T, doc string) *Detail {
	t.Helper()
	var d Detail
	if err := json.Unmarshal([]byte(doc), &d); err != nil {
		t.Fatal(err)
	}
	return &d
}

func fixtureIndex(t *testing.T) *Index {
	t.Helper()
	return buildWin([]*Detail{detail(t, fixtureMoney), detail(t, fixtureHolo), detail(t, fixtureServerOnly),
		detail(t, fixtureLSE), detail(t, fixtureCrash)})
}

// fixtureDB is a loader list for the fixtures.
func fixtureDB() LoaderDB {
	return loaderList("26.60.5-rc.1@1.26.60.05", "26.60.4@1.26.60.05", "26.60.0@1.26.60.05",
		"26.51.1@1.26.51.01", "26.51.0@1.26.51.01")
}

// loaderList is the loader list (LoaderDBFromDetail) of a file of
// LeviLamina whose versions are, in the file's order, "<version>@<client
// builds, comma-separated>" ("<version>" alone: no builds).
func loaderList(versions ...string) LoaderDB {
	d := &Detail{ID: LeviLaminaID}
	for _, v := range versions {
		version, builds, found := strings.Cut(v, "@")
		dv := DetailVersion{Version: version}
		if found {
			dv.Builds = &SideGames{Client: strings.Split(builds, ",")}
		}
		d.Versions = append(d.Versions, dv)
	}
	return LoaderDBFromDetail(d)
}

// The shared fixture (testdata/): https://levimc.org/api/v5/mods/index.json
// and four files of mods (<id>/index.json), as levimc.org served them on
// 2026-12-15 (Last-Modified: Tue, 15 Dec 2026 02:49:23 GMT),
// byte for byte (testdata/README.md).

func readTestdata(t *testing.T, path string, out any) {
	t.Helper()
	b, err := os.ReadFile(filepath.Join("testdata", filepath.FromSlash(path)))
	if err != nil {
		t.Fatal(err)
	}
	if err := json.Unmarshal(b, out); err != nil {
		t.Fatalf("%s: %v", path, err)
	}
}

// sharedDetail is a detail of the shared fixture.
func sharedDetail(t *testing.T, id string) *Detail {
	t.Helper()
	var d Detail
	readTestdata(t, id+"/index.json", &d)
	return &d
}

// catalogEntry is a mod of the shared fixture's index.json.
type catalogEntry struct {
	ID          string            `json:"id"`
	Name        string            `json:"name"`
	Description string            `json:"description"`
	Owner       string            `json:"owner"`
	Tags        []string          `json:"tags"`
	Side        []string          `json:"side"`
	Platform    []string          `json:"platform"`
	Games       *SideGames        `json:"games"`
	Kinds       []string          `json:"kinds"`
	Deps        map[string]string `json:"deps"`
	Stars       float64           `json:"stars"`
	Downloads   float64           `json:"downloads"`
	License     string            `json:"license"`
	Updated     string            `json:"updated"`
	Created     string            `json:"created"`
}

// sharedCatalog is every mod of the shared index as a Package with what
// the filters, the search and the sorts read, in the index's order: its game
// versions those of the client (a launcher's, protocol/lip-catalog.md,
// "Members"), without the launcher's side and platform otherwise.
func sharedCatalog(t *testing.T) []*Package {
	t.Helper()
	var doc struct {
		Mods []catalogEntry `json:"mods"`
	}
	readTestdata(t, "index.json", &doc)
	stars := make([]float64, len(doc.Mods))
	downloads := make([]float64, len(doc.Mods))
	for i, m := range doc.Mods {
		stars[i], downloads[i] = m.Stars, m.Downloads
	}
	ranks := Ranks(stars, downloads)
	out := make([]*Package, 0, len(doc.Mods))
	for i, m := range doc.Mods {
		license := LicenseOf(m.ID, m.License)
		out = append(out, &Package{Identifier: m.ID, Name: m.Name, Description: m.Description, Author: m.Owner, Owner: m.Owner,
			Tags: m.Tags, License: license, LicenseFamily: LicenseFamily(license), Stars: m.Stars, Downloads: m.Downloads,
			Percentile: ranks[i].Percentile, Heat: ranks[i].Heat, Updated: m.Updated,
			Created: m.Created, Side: m.Side, Platform: m.Platform, GameVersions: sideGames(m.Games, SideClient),
			Kinds: latestKinds(&Detail{Kinds: m.Kinds}), Deps: m.Deps, Order: i})
	}
	return out
}

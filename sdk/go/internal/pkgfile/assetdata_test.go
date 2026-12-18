package pkgfile

import (
	"encoding/json"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
)

func minimalManifest(t *testing.T, id, version string) *doc.Object {
	t.Helper()
	raw := `{"format":4,"id":"` + id + `","version":"` + version + `","variants":{"":[{"side":"server","platform":"win-x64"}]}}`
	v, err := doc.ParseJSONFile([]byte(raw))
	if err != nil {
		t.Fatal(err)
	}
	return v.(*doc.Object)
}

func TestAssetDataRoundTripNeverWritesWorlds(t *testing.T) {
	dir := t.TempDir()
	lf := &pkgmodel.LockFile{
		Format:   pkgmodel.Format,
		Side:     pkgmodel.SideServer,
		Platform: "win-x64",
		Packages: []pkgmodel.LockedPackage{
			{
				Manifest: minimalManifest(t, "example.com/pack", "1.0.0"),
				Variant:  "",
				Explicit: true,
				Ref:      "example.com/pack",
				Commit:   strings.Repeat("a", 40),
				Files:    []string{"packs/p1/manifest.json"},
				AssetData: map[string]json.RawMessage{
					"mcpack":  json.RawMessage(`{"packs":["uuid-1"]}`),
					"mcworld": json.RawMessage(`{"worlds":["worlds/Alpha"]}`),
				},
			},
		},
	}

	if err := SaveWorkspace(dir, lf); err != nil {
		t.Fatalf("SaveWorkspace: %v", err)
	}
	raw := string(MarshalWorkspace(lf))
	if !strings.Contains(raw, `"asset_data"`) {
		t.Fatalf("expected asset_data in marshaled state.json:\n%s", raw)
	}
	// Top-level "worlds" member on the package must NOT be emitted.
	var parsed struct {
		Packages []map[string]json.RawMessage `json:"packages"`
	}
	if err := json.Unmarshal([]byte(raw), &parsed); err != nil {
		t.Fatal(err)
	}
	if _, hasTopWorlds := parsed.Packages[0]["worlds"]; hasTopWorlds {
		t.Fatalf("state.json must never emit top-level worlds:\n%s", raw)
	}

	loaded, ok, err := LoadWorkspace(dir)
	if err != nil || !ok {
		t.Fatalf("LoadWorkspace = %v, %v", ok, err)
	}
	if len(loaded.Packages) != 1 {
		t.Fatalf("packages = %d", len(loaded.Packages))
	}
	got := loaded.Packages[0].AssetData
	if string(got["mcpack"]) != `{"packs":["uuid-1"]}` {
		t.Errorf("asset_data[mcpack] = %s", string(got["mcpack"]))
	}
	if string(got["mcworld"]) != `{"worlds":["worlds/Alpha"]}` {
		t.Errorf("asset_data[mcworld] = %s", string(got["mcworld"]))
	}
}

func TestLegacyWorldsNormalizedIntoAssetData(t *testing.T) {
	legacyJSON := `{
  "format": 4,
  "side": "server",
  "platform": "win-x64",
  "packages": [
    {
      "manifest": {
        "format": 4,
        "id": "example.com/worldpkg",
        "version": "1.0.0",
        "variants": {
          "": [{"side": "server", "platform": "win-x64"}]
        }
      },
      "variant": "",
      "explicit": true,
      "ref": "file:///tmp/world.zip",
      "files": [],
      "worlds": ["worlds/Castle", "worlds/Sky"]
    }
  ]
}`
	lf, err := ParseWorkspace([]byte(legacyJSON), "state.json")
	if err != nil {
		t.Fatalf("ParseWorkspace: %v", err)
	}
	got := lf.Packages[0].AssetData
	if string(got["mcworld"]) != `{"worlds":["worlds/Castle","worlds/Sky"]}` {
		t.Fatalf("normalized asset_data[mcworld] = %s", string(got["mcworld"]))
	}

	// Re-serializing emits asset_data only and never top-level worlds.
	rewritten := MarshalWorkspace(lf)
	var parsed struct {
		Packages []map[string]json.RawMessage `json:"packages"`
	}
	if err := json.Unmarshal(rewritten, &parsed); err != nil {
		t.Fatal(err)
	}
	if _, hasTopWorlds := parsed.Packages[0]["worlds"]; hasTopWorlds {
		t.Fatalf("rewritten state.json must not emit top-level worlds:\n%s", string(rewritten))
	}
	if _, hasAssetData := parsed.Packages[0]["asset_data"]; !hasAssetData {
		t.Fatalf("rewritten state.json missing asset_data:\n%s", string(rewritten))
	}
}

func TestLegacyWorldsIgnoredWhenAssetDataMcworldExists(t *testing.T) {
	mixedJSON := `{
  "format": 4,
  "side": "server",
  "platform": "win-x64",
  "packages": [
    {
      "manifest": {
        "format": 4,
        "id": "example.com/worldpkg",
        "version": "1.0.0",
        "variants": {
          "": [{"side": "server", "platform": "win-x64"}]
        }
      },
      "variant": "",
      "explicit": true,
      "ref": "file:///tmp/world.zip",
      "files": [],
      "asset_data": {
        "mcworld": {"worlds": ["worlds/New"]}
      },
      "worlds": ["worlds/Legacy"]
    }
  ]
}`
	lf, err := ParseWorkspace([]byte(mixedJSON), "state.json")
	if err != nil {
		t.Fatalf("ParseWorkspace: %v", err)
	}
	if got := string(lf.Packages[0].AssetData["mcworld"]); got != `{"worlds":["worlds/New"]}` {
		t.Fatalf("asset_data[mcworld] = %s, want existing asset_data preserved", got)
	}
}

func TestInvalidAssetDataRejected(t *testing.T) {
	badJSON := `{
  "format": 4,
  "side": "server",
  "platform": "win-x64",
  "packages": [
    {
      "manifest": {
        "format": 4,
        "id": "example.com/p",
        "version": "1.0.0",
        "variants": {"": [{"side": "server", "platform": "win-x64"}]}
      },
      "variant": "",
      "explicit": true,
      "ref": "file:///tmp/p.zip",
      "files": [],
      "asset_data": {"mcpack": "not-an-object"}
    }
  ]
}`
	if _, err := ParseWorkspace([]byte(badJSON), "state.json"); err == nil {
		t.Fatal("expected error for non-object asset_data entry")
	}
}

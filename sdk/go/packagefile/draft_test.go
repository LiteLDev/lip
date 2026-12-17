package packagefile

import (
	"os"
	"path/filepath"
	"strings"
	"testing"

	lip "github.com/LiteLDev/lip/sdk/go"
)

func strPtr(s string) *string { return &s }

func TestParseSerializeSelectEntry(t *testing.T) {
	tomlText := `format = 4
id = "github.com/owner/repo"
version = "1.2.3"

[info]
name = "My Mod"
description = "A test mod"
tags = ["utility"]

[[variants.""]]
side = "server"
platform = "win-x64"

[variants."".deps]
"github.com/LiteLDev/LeviLamina" = "^1.0.0"
"github.com/LiteLDev/minecraft#windows" = "1.21.130"
`
	d, err := Parse([]byte(tomlText))
	if err != nil {
		t.Fatalf("Parse: %v", err)
	}
	if d.Format != 4 || d.ID != "github.com/owner/repo" || d.Version != "1.2.3" {
		t.Fatalf("unexpected doc: %+v", d)
	}
	e := d.SelectEntry("", "server", "win-x64")
	if e == nil || e.Side != "server" || e.Platform != "win-x64" {
		t.Fatalf("SelectEntry = %+v", e)
	}
	if d.SelectEntry("", "client", "win-x64") != nil {
		t.Fatal("SelectEntry should return nil for non-matching side")
	}
	out, err := d.Serialize()
	if err != nil {
		t.Fatalf("Serialize: %v", err)
	}
	d2, err := Parse(out)
	if err != nil {
		t.Fatalf("re-Parse serialized: %v\n%s", err, out)
	}
	if d2.ID != d.ID || d2.Version != d.Version || len(d2.Variants) != len(d.Variants) {
		t.Fatalf("round-trip mismatch: %+v vs %+v", d2, d)
	}
}

func TestReadState(t *testing.T) {
	dir := t.TempDir()
	sf, err := ReadState(dir)
	if err != nil || sf != nil {
		t.Fatalf("empty workspace ReadState = %v, %v", sf, err)
	}
	stateJSON := `{
  "format": 4,
  "side": "server",
  "platform": "win-x64",
  "game": {"build": "1.21.130.4", "build_hint": "windows"},
  "packages": [
    {
      "manifest": {
        "format": 4,
        "id": "github.com/owner/repo",
        "version": "1.0.0",
        "variants": {"": [{"side": "server", "platform": "win-x64"}]}
      },
      "variant": "",
      "explicit": true,
      "ref": "github.com/owner/repo",
      "files": ["mods/repo/a.dll"]
    }
  ]
}`
	if err := os.MkdirAll(filepath.Join(dir, ".lip"), 0o755); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(filepath.Join(dir, StateFileName), []byte(stateJSON), 0o644); err != nil {
		t.Fatal(err)
	}
	sf, err = ReadState(dir)
	if err != nil || sf == nil {
		t.Fatalf("ReadState = %v, %v", sf, err)
	}
	if sf.Game == nil || sf.Game.Build != "1.21.130.4" || sf.Game.BuildHint != "windows" {
		t.Fatalf("Game = %+v", sf.Game)
	}
	if len(sf.Packages) != 1 || sf.Packages[0].Manifest == nil || sf.Packages[0].Manifest.ID != "github.com/owner/repo" {
		t.Fatalf("Packages = %+v", sf.Packages)
	}
}

func TestDraftLifecycle(t *testing.T) {
	// New draft without text
	d, err := OpenDraft(nil)
	if err != nil {
		t.Fatal(err)
	}
	if issues := d.Check(); len(issues) == 0 {
		t.Fatal("new draft without id should have issues")
	}
	if err := d.Set("id", strPtr("github.com/owner/repo")); err != nil {
		t.Fatal(err)
	}
	if err := d.Set("info.name", strPtr("Demo")); err != nil {
		t.Fatal(err)
	}
	if issues := d.Check(); len(issues) != 0 {
		t.Fatalf("valid draft had issues: %+v", issues)
	}
	saved := d.Save()
	parsed, err := Parse(saved)
	if err != nil {
		t.Fatalf("Parse saved draft: %v\n%s", err, saved)
	}
	if parsed.ID != "github.com/owner/repo" || parsed.Info == nil || parsed.Info.Name == nil || *parsed.Info.Name != "Demo" {
		t.Fatalf("parsed = %+v", parsed)
	}

	// Open existing TOML with comments and preserve unchanged text on Set/Save
	original := "# top comment\nformat = 4\nid = \"github.com/owner/repo\"\nversion = \"1.0.0\" # inline\n\n[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n"
	d2, err := OpenDraft([]byte(original))
	if err != nil {
		t.Fatal(err)
	}
	if err := d2.Set("version", strPtr("2.0.0")); err != nil {
		t.Fatal(err)
	}
	patched := string(d2.Save())
	if !strings.Contains(patched, "# top comment") || !strings.Contains(patched, "# inline") || !strings.Contains(patched, `"2.0.0"`) {
		t.Fatalf("patched did not preserve comments:\n%s", patched)
	}
	if err := d2.Set("info.name", nil); err != nil {
		t.Fatal(err)
	}

	// Invalid TOML returns CodeTOMLParse
	if _, err := OpenDraft([]byte("format = [")); lip.CodeOf(err) != lip.CodeTOMLParse {
		t.Fatalf("invalid toml code = %q", lip.CodeOf(err))
	}
}

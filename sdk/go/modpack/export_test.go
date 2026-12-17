package modpack

import (
	"archive/zip"
	"context"
	"os"
	"path/filepath"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/packagefile"
	"github.com/LiteLDev/lip/sdk/go/versions"
)

func writeFile(t *testing.T, path, text string) {
	t.Helper()
	if err := os.MkdirAll(filepath.Dir(path), 0o755); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(path, []byte(text), 0o644); err != nil {
		t.Fatal(err)
	}
}

func TestPlanManifestAndWrite(t *testing.T) {
	ctx := context.Background()
	ws := t.TempDir()
	writeFile(t, filepath.Join(ws, "mods", "MyMod", "manifest.json"), `{"name":"MyMod","version":"1.0.0"}`)
	writeFile(t, filepath.Join(ws, "mods", "MyMod", "MyMod.dll"), "dll")
	writeFile(t, filepath.Join(ws, "mods", "RemoteMod", "config", "settings.json"), `{"a":1}`)
	writeFile(t, filepath.Join(ws, "worlds", "MyWorld", "level.dat"), "worlddata")
	writeFile(t, filepath.Join(ws, "worlds", "MyWorld", "levelname.txt"), "Cool World\n")

	llDoc := &packagefile.Document{
		Format:  4,
		ID:      "github.com/LiteLDev/LeviLamina",
		Version: "1.0.0",
		Variants: []packagefile.VariantEntries{{
			Name:    "",
			Entries: []packagefile.Entry{{Side: "server", Platform: "win-x64"}},
		}},
	}
	remoteDoc := &packagefile.Document{
		Format:  4,
		ID:      "github.com/example/RemoteMod",
		Version: "2.1.0",
		Variants: []packagefile.VariantEntries{{
			Name:    "",
			Entries: []packagefile.Entry{{Side: "server", Platform: "win-x64"}},
		}},
	}
	state := packagefile.StateFile{
		Format:   4,
		Side:     "server",
		Platform: "win-x64",
		Game:     &packagefile.StateGame{Build: "1.21.130.4", BuildHint: "windows"},
		Packages: []packagefile.StatePackage{
			{Manifest: llDoc, Explicit: true, Ref: "github.com/LiteLDev/LeviLamina", Files: []string{"mods/LeviLamina/ll.dll"}},
			{Manifest: remoteDoc, Explicit: true, Ref: "github.com/example/RemoteMod", Files: []string{"mods/RemoteMod/r.dll"}},
		},
	}
	gv, ok := versions.ParseGame("1.21.130.4")
	if !ok {
		t.Fatal("ParseGame")
	}
	gv.BuildHint = "windows"

	plan, err := Plan(ctx, ws, state, gv)
	if err != nil {
		t.Fatalf("Plan: %v", err)
	}
	if plan.Loader == nil || *plan.Loader != "1.0.0" {
		t.Fatalf("Loader = %v, want 1.0.0", plan.Loader)
	}
	if len(plan.Items) < 3 {
		t.Fatalf("expected mod, config, world items, got %+v", plan.Items)
	}

	meta := ModpackMeta{
		ID:          "github.com/example/pack",
		Version:     "1.0.0",
		Name:        "Example Pack",
		Description: "Pack description",
	}
	manifestBytes, err := plan.Manifest(nil, meta, "win-x64")
	if err != nil {
		t.Fatalf("Manifest: %v", err)
	}
	text := string(manifestBytes)
	if !strings.Contains(text, `"@modpack" = "*"`) ||
		!strings.Contains(text, `"github.com/LiteLDev/minecraft" = "1.21.130-patch.4"`) ||
		!strings.Contains(text, `"github.com/LiteLDev/LeviLamina" = "1.0.0"`) {
		t.Fatalf("unexpected manifest:\n%s", text)
	}

	outPath := filepath.Join(t.TempDir(), "pack.zip")
	if err := plan.Write(ctx, ws, []string{"world:MyWorld"}, meta, outPath); err != nil {
		t.Fatalf("Write: %v", err)
	}
	zr, err := zip.OpenReader(outPath)
	if err != nil {
		t.Fatalf("OpenReader: %v", err)
	}
	defer zr.Close()
	names := map[string]bool{}
	for _, f := range zr.File {
		names[f.Name] = true
	}
	if !names["lip.toml"] || !names["content/mcmod/MyMod.mcmod"] || !names["config/mcmod/RemoteMod/config/settings.json"] {
		t.Fatalf("missing expected archive entries: %v", names)
	}
	if names["content/mcworld/Cool World.mcworld"] {
		t.Fatalf("excluded world was written into archive")
	}
}

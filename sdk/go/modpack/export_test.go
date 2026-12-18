package modpack

import (
	"archive/zip"
	"context"
	"os"
	"path/filepath"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/host"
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

	plan, err := Plan(ctx, ws, state, gv, nil)
	if err != nil {
		t.Fatalf("Plan: %v", err)
	}
	if plan.Loader == nil || *plan.Loader != "1.0.0" {
		t.Fatalf("Loader = %v, want 1.0.0", plan.Loader)
	}
	if len(plan.Items) < 5 {
		t.Fatalf("expected dependency, mod, config, world items, got %+v", plan.Items)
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
	if err := plan.Write(ctx, ws, []string{"world:MyWorld"}, meta, outPath, nil); err != nil {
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

type captureReporter struct {
	records []host.Progress
}

func (c *captureReporter) Info(string)              {}
func (c *captureReporter) Success(string)           {}
func (c *captureReporter) Warning(string)           {}
func (c *captureReporter) Error(string)             {}
func (c *captureReporter) Progress(p host.Progress) { c.records = append(c.records, p) }

func TestPlanOptionsKindDependencyAndProgress(t *testing.T) {
	ctx := context.Background()
	ws := t.TempDir()
	ext := t.TempDir()
	bp := filepath.Join(ext, "bp")
	rp := filepath.Join(ext, "rp")
	sp := filepath.Join(ext, "sp")
	worlds := filepath.Join(ext, "worlds")
	writeFile(t, filepath.Join(bp, "MyBP", "manifest.json"), `{"header":{"name":"My BP","uuid":"11111111-1111-1111-1111-111111111111","version":[1,0,0]}}`)
	writeFile(t, filepath.Join(worlds, "W1", "level.dat"), "world-bytes")
	writeFile(t, filepath.Join(worlds, "W1", "levelname.txt"), "Client World\n")

	llDoc := &packagefile.Document{
		Format:  4,
		ID:      "github.com/LiteLDev/LeviLamina",
		Version: "1.0.0",
		Variants: []packagefile.VariantEntries{{
			Name:    "",
			Entries: []packagefile.Entry{{Side: "client", Platform: "win-x64"}},
		}},
	}
	modDoc := &packagefile.Document{
		Format:  4,
		ID:      "github.com/example/OptMod",
		Version: "0.5.0",
		Variants: []packagefile.VariantEntries{{
			Name:    "",
			Entries: []packagefile.Entry{{Side: "client", Platform: "win-x64"}},
		}},
	}
	state := packagefile.StateFile{
		Format:   4,
		Side:     "client",
		Platform: "win-x64",
		Packages: []packagefile.StatePackage{
			{Manifest: llDoc, Explicit: true, Ref: "github.com/LiteLDev/LeviLamina", Files: []string{"mods/LeviLamina/ll.dll"}},
			{Manifest: modDoc, Explicit: true, Ref: "github.com/example/OptMod", Files: []string{"mods/OptMod/m.dll"}},
		},
	}
	gv, ok := versions.ParseGame("1.21.130.4")
	if !ok {
		t.Fatal("ParseGame")
	}

	plan, err := Plan(ctx, ws, state, gv, &PlanOptions{
		BehaviorPacks: bp,
		ResourcePacks: rp,
		SkinPacks:     sp,
		Worlds:        worlds,
	})
	if err != nil {
		t.Fatalf("Plan: %v", err)
	}
	var depIDs []string
	hasBP, hasWorld := false, false
	for _, it := range plan.Items {
		switch it.Kind {
		case KindDependency:
			depIDs = append(depIDs, it.ID)
		case KindBehaviorPack:
			hasBP = true
		case KindWorld:
			hasWorld = true
		}
	}
	if len(depIDs) != 2 || !hasBP || !hasWorld {
		t.Fatalf("unexpected plan items: deps=%v hasBP=%v hasWorld=%v items=%+v", depIDs, hasBP, hasWorld, plan.Items)
	}

	meta := ModpackMeta{ID: "github.com/example/clientpack", Version: "1.0.0", Name: "Client Pack"}
	// Excluding optional dependency removes it from manifest; excluding LeviLamina keeps it because Required=true.
	manifestBytes, err := plan.Manifest([]string{"dependency:github.com/example/OptMod", "dependency:github.com/LiteLDev/LeviLamina"}, meta, "win-x64")
	if err != nil {
		t.Fatalf("Manifest: %v", err)
	}
	if strings.Contains(string(manifestBytes), "OptMod") {
		t.Fatalf("excluded optional dependency still in manifest:\n%s", manifestBytes)
	}
	if !strings.Contains(string(manifestBytes), "LeviLamina") {
		t.Fatalf("required LeviLamina missing from manifest:\n%s", manifestBytes)
	}

	rep := &captureReporter{}
	outPath := filepath.Join(t.TempDir(), "client.mcmodpack")
	if err := plan.Write(ctx, ws, []string{"dependency:github.com/example/OptMod"}, meta, outPath, rep); err != nil {
		t.Fatalf("Write: %v", err)
	}
	if len(rep.records) < 2 || !rep.records[len(rep.records)-1].Done || rep.records[len(rep.records)-1].Unit != host.UnitBytes {
		t.Fatalf("unexpected progress records: %+v", rep.records)
	}
}

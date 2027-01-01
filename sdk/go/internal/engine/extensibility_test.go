package engine

import (
	"context"
	"encoding/json"
	"errors"
	"os"
	"path/filepath"
	"slices"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/host"
	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
	"github.com/LiteLDev/lip/sdk/go/internal/packagefile"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/internal/txn"
)

// --- Fake AssetHandler & SourceProvider for black-box Core SDK tests ---

type mockAssetHandler struct {
	handled         map[string]bool
	planFn          func(ctx context.Context, req host.AssetPlanRequest) (*host.AssetPlanResult, error)
	finalizeFn      func(ctx context.Context, req host.AssetFinalizeRequest) ([]host.FileWrite, error)
	scanFn          func(ctx context.Context, req host.UnownedScanRequest) ([]host.AdoptedContent, error)
	planCalls       []host.AssetPlanRequest
	finalizeCalls   []host.AssetFinalizeRequest
	scanUnownedCall int
}

func (m *mockAssetHandler) Handles(assetType string) bool {
	return m.handled[assetType]
}

func (m *mockAssetHandler) PlanInstall(ctx context.Context, req host.AssetPlanRequest) (*host.AssetPlanResult, error) {
	m.planCalls = append(m.planCalls, req)
	if m.planFn != nil {
		return m.planFn(ctx, req)
	}
	return &host.AssetPlanResult{}, nil
}

func (m *mockAssetHandler) FinalizeAssets(ctx context.Context, req host.AssetFinalizeRequest) ([]host.FileWrite, error) {
	m.finalizeCalls = append(m.finalizeCalls, req)
	if m.finalizeFn != nil {
		return m.finalizeFn(ctx, req)
	}
	return nil, nil
}

func (m *mockAssetHandler) ScanUnowned(ctx context.Context, req host.UnownedScanRequest) ([]host.AdoptedContent, error) {
	m.scanUnownedCall++
	if m.scanFn != nil {
		return m.scanFn(ctx, req)
	}
	return nil, nil
}

type memArchiveReader struct {
	files map[string][]byte
}

func (r *memArchiveReader) Files() []string {
	out := make([]string, 0, len(r.files))
	for k := range r.files {
		out = append(out, k)
	}
	slices.Sort(out)
	return out
}

func (r *memArchiveReader) Open(_ context.Context, file string) ([]byte, error) {
	b, ok := r.files[file]
	if !ok {
		return nil, &liperr.Error{Code: liperr.CodeNotFound, Message: file + " not found"}
	}
	return append([]byte(nil), b...), nil
}

func (r *memArchiveReader) Close() error { return nil }

type mockSourceProvider struct {
	prefix        string
	versions      map[string][]host.ProvidedVersion
	packages      map[string]*host.ProvidedPackage // key: location+"@"+version
	readLocalFn   func(ctx context.Context, path, side, platform string) (*host.ProvidedPackage, error)
	listCalls     []host.SourceQuery
	readCalls     []string
	readLocalPath []string
}

func (s *mockSourceProvider) HandlesLocation(location string) bool {
	return s.prefix != "" && strings.HasPrefix(strings.ToLower(location), strings.ToLower(s.prefix))
}

func (s *mockSourceProvider) ListVersions(_ context.Context, query host.SourceQuery) ([]host.ProvidedVersion, error) {
	s.listCalls = append(s.listCalls, query)
	return s.versions[query.Location], nil
}

func (s *mockSourceProvider) ReadPackage(_ context.Context, query host.SourceQuery, version string) (*host.ProvidedPackage, error) {
	key := query.Location + "@" + version
	s.readCalls = append(s.readCalls, key)
	return s.packages[key], nil
}

func (s *mockSourceProvider) ReadLocal(ctx context.Context, path, side, platform string) (*host.ProvidedPackage, error) {
	s.readLocalPath = append(s.readLocalPath, path)
	if s.readLocalFn != nil {
		return s.readLocalFn(ctx, path, side, platform)
	}
	return nil, nil
}

// --- AssetHandler 2-phase tests ---

func TestAssetHandlerTwoPhaseInstallStateAndFinalize(t *testing.T) {
	ctx := context.Background()
	h := newHarness(t)

	ah := &mockAssetHandler{
		handled: map[string]bool{"mcpack": true, "mcworld": true},
		planFn: func(_ context.Context, req host.AssetPlanRequest) (*host.AssetPlanResult, error) {
			if req.AssetType == "mcpack" {
				// Accumulate hints into ExistingState across two mcpack assets!
				var state struct {
					Hints []string `json:"hints"`
				}
				if len(req.ExistingState) > 0 {
					_ = json.Unmarshal(req.ExistingState, &state)
				}
				state.Hints = append(state.Hints, req.AssetHint)
				raw, _ := json.Marshal(state)
				var writes []host.PlannedWrite
				for _, k := range req.Archive.Files() {
					key := k
					writes = append(writes, host.PlannedWrite{
						Dest:          "packs/" + k,
						SourceArchive: req.Archive,
						SourceKey:     &key,
						Owned:         true,
					})
				}
				return &host.AssetPlanResult{Writes: writes, State: raw}, nil
			}
			// mcworld: Owned=false, SkipIfExists=true
			var writes []host.PlannedWrite
			for _, k := range req.Archive.Files() {
				key := k
				writes = append(writes, host.PlannedWrite{
					Dest:          "worlds/Demo/" + k,
					SourceArchive: req.Archive,
					SourceKey:     &key,
					Owned:         false,
					SkipIfExists:  true,
				})
			}
			return &host.AssetPlanResult{
				Writes: writes,
				State:  json.RawMessage(`{"worlds":["worlds/Demo"]}`),
			}, nil
		},
		finalizeFn: func(_ context.Context, req host.AssetFinalizeRequest) ([]host.FileWrite, error) {
			summary, _ := json.Marshal(map[string]any{
				"installed":   len(req.Installed),
				"uninstalled": len(req.Uninstalled),
			})
			return []host.FileWrite{{Path: "worlds/Demo/active_index.json", Content: summary}}, nil
		},
	}
	h.setAssetHandler(ah)

	// Pre-populate an existing world file to verify Owned=false + SkipIfExists=true keeps it.
	h.addFile("worlds/Demo/existing.dat", "keep-me")

	h.addDownload("https://example.com/p1.mcpack", zipOf("p1.txt", "one"))
	h.addDownload("https://example.com/p2.mcpack", zipOf("p2.txt", "two"))
	h.addDownload("https://example.com/w.mcworld", zipOf("existing.dat", "new-ignored", "fresh.dat", "fresh"))
	h.addTag("example.com/bundle", "1.0.0", "lip.toml", pkgJSON("example.com/bundle", "1.0.0", `"assets": [
		{ "type": "mcpack", "urls": ["https://example.com/p1.mcpack"] },
		{ "type": "mcpack", "urls": ["https://example.com/p2.mcpack"] },
		{ "type": "mcworld", "urls": ["https://example.com/w.mcworld"] }
	]`))

	// 1. DryRun calls PlanInstall but SKIPS FinalizeAssets and writes nothing!
	if err := h.e.Install(ctx, []string{"example.com/bundle"}, OperationOptions{DryRun: true}); err != nil {
		t.Fatalf("dry-run Install: %v", err)
	}
	if len(ah.planCalls) != 3 {
		t.Fatalf("dry-run planCalls = %d, want 3", len(ah.planCalls))
	}
	if len(ah.finalizeCalls) != 0 {
		t.Fatalf("dry-run called FinalizeAssets %d times, want 0", len(ah.finalizeCalls))
	}
	if h.exists("packs/p1.txt") || h.exists("worlds/Demo/active_index.json") || h.hasLock() {
		t.Fatal("dry-run mutated workspace")
	}

	// 2. Real install executes PlanInstall + Apply + FinalizeAssets.
	ah.planCalls = nil
	if err := h.e.Install(ctx, []string{"example.com/bundle"}, OperationOptions{}); err != nil {
		t.Fatalf("Install: %v", err)
	}
	if len(ah.finalizeCalls) != 1 {
		t.Fatalf("finalizeCalls = %d, want 1", len(ah.finalizeCalls))
	}
	fReq := ah.finalizeCalls[0]
	if len(fReq.Installed) != 1 || len(fReq.Uninstalled) != 0 {
		t.Fatalf("finalize req = %+v", fReq)
	}
	if !slices.Equal(fReq.Installed[0].AssetTypes, []string{"mcpack", "mcworld"}) {
		t.Errorf("assetTypes = %v", fReq.Installed[0].AssetTypes)
	}
	if got := string(fReq.Installed[0].AssetData["mcpack"]); got != `{"hints":["https://example.com/p1.mcpack","https://example.com/p2.mcpack"]}` {
		t.Errorf("accumulated ExistingState assetData[mcpack] = %s", got)
	}

	// Verify file contents and ownership.
	if h.read("packs/p1.txt") != "one" || h.read("packs/p2.txt") != "two" {
		t.Fatal("owned mcpack files not written")
	}
	if h.read("worlds/Demo/existing.dat") != "keep-me" {
		t.Fatalf("SkipIfExists file overwritten: %q", h.read("worlds/Demo/existing.dat"))
	}
	if h.read("worlds/Demo/fresh.dat") != "fresh" {
		t.Fatalf("unowned fresh file not written: %q", h.read("worlds/Demo/fresh.dat"))
	}
	if h.read("worlds/Demo/active_index.json") != `{"installed":1,"uninstalled":0}` {
		t.Fatalf("finalized file = %q", h.read("worlds/Demo/active_index.json"))
	}

	// Verify state.json via Engine.Packages AND packagefile.ReadState.
	pkgs, err := h.e.Packages(ctx)
	if err != nil || len(pkgs) != 1 {
		t.Fatalf("Packages = %+v, %v", pkgs, err)
	}
	if !slices.Equal(pkgs[0].Files, []string{"packs/p1.txt", "packs/p2.txt"}) {
		t.Errorf("owned Files = %v (unowned world files must not be recorded)", pkgs[0].Files)
	}
	if string(pkgs[0].AssetData["mcworld"]) != `{"worlds":["worlds/Demo"]}` {
		t.Errorf("Packages.AssetData[mcworld] = %s", string(pkgs[0].AssetData["mcworld"]))
	}
	sf, err := packagefile.ReadState(h.root)
	if err != nil || sf == nil || len(sf.Packages) != 1 {
		t.Fatalf("ReadState = %+v, %v", sf, err)
	}
	if string(sf.Packages[0].AssetData["mcpack"]) == "" {
		t.Error("packagefile.ReadState missing asset_data[mcpack]")
	}

	// 3. Install an unrelated second package and verify bundle's asset_data is preserved verbatim!
	h.addLib("1.0.0", false)
	if err := h.e.Install(ctx, []string{libID}, OperationOptions{}); err != nil {
		t.Fatalf("Install lib: %v", err)
	}
	pkgs, _ = h.e.Packages(ctx)
	if string(pkgs[0].AssetData["mcpack"]) != `{"hints":["https://example.com/p1.mcpack","https://example.com/p2.mcpack"]}` {
		t.Fatalf("untouched package asset_data lost: %+v", pkgs[0].AssetData)
	}

	// 4. Uninstall bundle: owned files deleted, unowned world files KEPT, FinalizeAssets receives Uninstalled!
	ah.finalizeCalls = nil
	if err := h.e.Uninstall(ctx, []string{"example.com/bundle"}, OperationOptions{}); err != nil {
		t.Fatalf("Uninstall: %v", err)
	}
	if h.exists("packs/p1.txt") || h.exists("packs/p2.txt") {
		t.Fatal("owned files not deleted on uninstall")
	}
	if !h.exists("worlds/Demo/existing.dat") || !h.exists("worlds/Demo/fresh.dat") {
		t.Fatal("unowned files must never be deleted on uninstall")
	}
	if len(ah.finalizeCalls) != 1 || len(ah.finalizeCalls[0].Uninstalled) != 1 {
		t.Fatalf("uninstall finalizeCalls = %+v", ah.finalizeCalls)
	}
	if string(ah.finalizeCalls[0].Uninstalled[0].AssetData["mcworld"]) != `{"worlds":["worlds/Demo"]}` {
		t.Errorf("uninstalled AssetData = %+v", ah.finalizeCalls[0].Uninstalled[0].AssetData)
	}
}

func TestFinalizeAssetsErrorRollsBackTransactionAtomically(t *testing.T) {
	ctx := context.Background()
	h := newHarness(t)

	hostFailure := errors.New("custom host finalize error")
	ah := &mockAssetHandler{
		handled: map[string]bool{"mcpack": true},
		planFn: func(_ context.Context, req host.AssetPlanRequest) (*host.AssetPlanResult, error) {
			return &host.AssetPlanResult{
				Writes: []host.PlannedWrite{{
					Dest:    "packs/a.txt",
					Content: []byte("written-before-finalize"),
					Owned:   true,
				}},
			}, nil
		},
		finalizeFn: func(_ context.Context, _ host.AssetFinalizeRequest) ([]host.FileWrite, error) {
			return nil, hostFailure
		},
	}
	h.setAssetHandler(ah)
	h.addDownload("https://example.com/p.mcpack", zipOf("a.txt", "a"))
	h.addTag("example.com/p", "1.0.0", "lip.toml", pkgJSON("example.com/p", "1.0.0",
		`"assets": [{"type": "mcpack", "urls": ["https://example.com/p.mcpack"]}]`))

	before := h.snapshot()
	err := h.e.Install(ctx, []string{"example.com/p"}, OperationOptions{})
	if !errors.Is(err, hostFailure) {
		t.Fatalf("err = %v, want host error preserved", err)
	}
	if h.exists("packs/a.txt") || h.hasLock() || txn.HasJournal(h.root) {
		t.Fatalf("rollback incomplete: a.txt=%v lock=%v journal=%v", h.exists("packs/a.txt"), h.hasLock(), txn.HasJournal(h.root))
	}
	after := h.snapshot()
	delete(after, ".lip")
	equalMaps(t, after, before)
}

func TestUnsupportedAssetFailsEarlyWithoutMutation(t *testing.T) {
	ctx := context.Background()
	h := newHarness(t)
	h.setAssetHandler(&mockAssetHandler{handled: map[string]bool{"mcpack": true}})

	h.addDownload("https://example.com/m.mcmod", zipOf("a.dll", "bin"))
	h.addTag("example.com/m", "1.0.0", "lip.toml", pkgJSON("example.com/m", "1.0.0",
		`"assets": [{"type": "mcmod", "urls": ["https://example.com/m.mcmod"]}]`))

	before := h.snapshot()
	err := h.e.Install(ctx, []string{"example.com/m"}, OperationOptions{})
	if liperr.CodeOf(err) != liperr.CodeUnsupportedAsset {
		t.Fatalf("codeOf(%v) = %q, want %q", err, liperr.CodeOf(err), liperr.CodeUnsupportedAsset)
	}
	after := h.snapshot()
	delete(after, ".lip")
	equalMaps(t, after, before)
	if h.hasLock() {
		t.Fatal("state.json created on early failure")
	}
}

func TestAdoptDelegatesToAssetHandlerScanUnowned(t *testing.T) {
	ctx := context.Background()
	h := newHarness(t)

	// Place unowned content on disk.
	h.addFile("custom/Widget/widget.bin", "payload")
	widgetDir := h.path("custom/Widget")
	manifestTOML := []byte("format = 4\nid = \"levimc.internal/custom/widget\"\nversion = \"1.2.3\"\n\n[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n")

	ah := &mockAssetHandler{
		handled: map[string]bool{},
		scanFn: func(_ context.Context, req host.UnownedScanRequest) ([]host.AdoptedContent, error) {
			for _, inst := range req.Installed {
				if inst.Identity == "levimc.internal/custom/widget" {
					return nil, nil
				}
			}
			return []host.AdoptedContent{{
				ID:              "levimc.internal/custom/widget",
				Version:         "1.2.3",
				Name:            "Widget",
				AssetType:       "mcmod",
				Label:           "custom/Widget",
				Manifest:        manifestTOML,
				ContentPath:     widgetDir,
				ContentFileName: "content/Widget.mcmod",
				Files:           []string{"custom/Widget/widget.bin"},
				AssetData: map[string]json.RawMessage{
					"mcmod": json.RawMessage(`{"dir":"custom/Widget"}`),
				},
			}}, nil
		},
	}
	h.setAssetHandler(ah)

	adopted, err := h.e.Adopt(ctx)
	if err != nil {
		t.Fatalf("Adopt: %v", err)
	}
	if !slices.Equal(adopted, []string{"levimc.internal/custom/widget"}) {
		t.Fatalf("adopted = %v", adopted)
	}
	pkgs, err := h.e.Packages(ctx)
	if err != nil || len(pkgs) != 1 {
		t.Fatalf("Packages = %+v, %v", pkgs, err)
	}
	if !strings.HasPrefix(pkgs[0].Ref, "file:") || !strings.Contains(pkgs[0].Ref, ".lip/local/") {
		t.Errorf("Ref = %q, want file: URI under .lip/local/", pkgs[0].Ref)
	}
	if string(pkgs[0].AssetData["mcmod"]) != `{"dir":"custom/Widget"}` {
		t.Errorf("AssetData = %+v", pkgs[0].AssetData)
	}

	// Second Adopt is idempotent.
	adopted2, err := h.e.Adopt(ctx)
	if err != nil || len(adopted2) != 0 {
		t.Fatalf("second Adopt = %v, %v", adopted2, err)
	}
}

// --- SourceProvider tests ---

func TestSourceProviderRemoteInstallHasNoCommit(t *testing.T) {
	ctx := context.Background()
	h := newHarness(t)

	sp := &mockSourceProvider{
		prefix: "thirdparty.example/",
		versions: map[string][]host.ProvidedVersion{
			"thirdparty.example/123": {
				{Version: "2.0.0"},
				{Version: "1.0.0"},
			},
		},
		packages: map[string]*host.ProvidedPackage{
			"thirdparty.example/123@2.0.0": {
				Manifest: []byte("format = 4\nid = \"thirdparty.example/123\"\nversion = \"2.0.0\"\n\n[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n\n[[variants.\"\".assets]]\ntype = \"self\"\n[[variants.\"\".assets.place]]\nsrc = \"data.txt\"\ndest = \"out/data.txt\"\n"),
				Archive:  &memArchiveReader{files: map[string][]byte{"data.txt": []byte("v2-content")}},
			},
			"thirdparty.example/123@1.0.0": {
				Manifest: []byte("format = 4\nid = \"thirdparty.example/123\"\nversion = \"1.0.0\"\n\n[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n\n[[variants.\"\".assets]]\ntype = \"self\"\n[[variants.\"\".assets.place]]\nsrc = \"data.txt\"\ndest = \"out/data.txt\"\n"),
				Archive:  &memArchiveReader{files: map[string][]byte{"data.txt": []byte("v1-content")}},
			},
		},
	}
	h.setSourceProvider(sp)

	// Install pinned v1.0.0
	if err := h.e.Install(ctx, []string{"thirdparty.example/123@1.0.0"}, OperationOptions{}); err != nil {
		t.Fatalf("Install v1: %v", err)
	}
	if h.read("out/data.txt") != "v1-content" {
		t.Fatalf("data.txt = %q", h.read("out/data.txt"))
	}
	lf := h.lock()
	if len(lf.Packages) != 1 || lf.Packages[0].Commit != "" {
		t.Fatalf("SourceProvider package must have no commit, got %+v", lf.Packages)
	}

	// Update to latest (v2.0.0)
	if err := h.e.Update(ctx, []string{"thirdparty.example/123"}, OperationOptions{}); err != nil {
		t.Fatalf("Update v2: %v", err)
	}
	if h.read("out/data.txt") != "v2-content" {
		t.Fatalf("updated data.txt = %q", h.read("out/data.txt"))
	}
	if h.lock().Packages[0].Commit != "" {
		t.Fatal("updated SourceProvider package must have no commit")
	}
}

func TestSourceProviderReadLocalStoreAndDirectInstall(t *testing.T) {
	ctx := context.Background()
	h := newHarness(t)

	localFile := filepath.Join(t.TempDir(), "cool.custom")
	h.writeOutside(localFile, "raw-custom-bytes")

	contentType := "self"
	pkgName := "CoolPkg"
	manifest := []byte("format = 4\nid = \"levimc.internal/custom/cool\"\nversion = \"1.0.0\"\n\n[info]\nname = \"CoolPkg\"\n\n[[variants.\"\"]]\nside = \"server\"\nplatform = \"win-x64\"\n\n[[variants.\"\".assets]]\ntype = \"self\"\n[[variants.\"\".assets.place]]\nsrc = \"hello.txt\"\ndest = \"cool/hello.txt\"\n")

	sp := &mockSourceProvider{
		readLocalFn: func(_ context.Context, path, side, platform string) (*host.ProvidedPackage, error) {
			return &host.ProvidedPackage{
				Manifest:    manifest,
				Archive:     &memArchiveReader{files: map[string][]byte{"hello.txt": []byte("hello-local")}},
				LocalStore:  true,
				ContentType: &contentType,
				Name:        &pkgName,
			}, nil
		},
	}
	h.setSourceProvider(sp)

	// 1. Engine.ReadLocal + Engine.Store
	lp, err := h.e.ReadLocal(ctx, localFile)
	if err != nil {
		t.Fatalf("ReadLocal: %v", err)
	}
	if lp.ID != "levimc.internal/custom/cool" || lp.Version != "1.0.0" || lp.Name != "CoolPkg" || lp.Type != "self" {
		t.Fatalf("LocalPackage = %+v", lp)
	}
	storedPath, err := h.e.Store(ctx, lp)
	if err != nil {
		t.Fatalf("Store: %v", err)
	}
	if !strings.Contains(filepath.ToSlash(storedPath), "/.lip/local/") {
		t.Fatalf("storedPath = %q", storedPath)
	}

	// 2. Direct Install of unrecognized local file delegates to ReadLocal;
	// DryRun does NOT create new files under .lip/local, real Install stores & records .lip/local/<sha256>.
	h2 := newHarness(t)
	h2.setSourceProvider(sp)
	if err := h2.e.Install(ctx, []string{localFile}, OperationOptions{DryRun: true}); err != nil {
		t.Fatalf("DryRun direct Install: %v", err)
	}
	if h2.dirExists(".lip/local") {
		t.Fatal("DryRun must not write .lip/local")
	}
	if err := h2.e.Install(ctx, []string{localFile}, OperationOptions{}); err != nil {
		t.Fatalf("Direct Install: %v", err)
	}
	if h2.read("cool/hello.txt") != "hello-local" {
		t.Fatalf("hello.txt = %q", h2.read("cool/hello.txt"))
	}
	if !strings.Contains(h2.lock().Packages[0].Ref, ".lip/local/") {
		t.Fatalf("Ref = %q, expected .lip/local/", h2.lock().Packages[0].Ref)
	}
}

// --- ReleaseLocalOwner & ProtectedDirs tests ---

func TestReleaseLocalOwner(t *testing.T) {
	ctx := context.Background()
	h := newHarness(t)

	// Invalid prefixes return false, nil without changing anything.
	for _, bad := range []string{"", "/", "/mods/foo", "../foo", "mods/../foo", `mods\foo`, "mods/foo\x00", ".lip", ".lip/local", "C:foo"} {
		ok, err := h.e.ReleaseLocalOwner(ctx, bad)
		if err != nil || ok {
			t.Errorf("ReleaseLocalOwner(%q) = %v, %v; want false, nil", bad, ok, err)
		}
	}

	// Workspace without state file returns true, nil and writes nothing.
	if ok, err := h.e.ReleaseLocalOwner(ctx, "mods/Nothing/"); err != nil || !ok || h.hasLock() {
		t.Fatalf("empty workspace: %v, %v, hasLock=%v", ok, err, h.hasLock())
	}

	// Install a droppable local package owning files under "addons/MyAddon/".
	zipPath := filepath.Join(t.TempDir(), "myaddon.zip")
	if err := os.WriteFile(zipPath, zipOf(
		"lip.toml", pkgJSON("example.com/myaddon", "1.0.0", selfAsset("a.txt", "addons/MyAddon/a.txt")),
		"a.txt", "addon-data",
	), 0o644); err != nil {
		t.Fatal(err)
	}
	if err := h.e.Install(ctx, []string{zipPath}, OperationOptions{}); err != nil {
		t.Fatalf("Install local: %v", err)
	}

	// Create an interrupted journal change that ReleaseLocalOwner must recover first!
	killed, err := txn.Begin(h.root, txn.Options{})
	if err != nil {
		t.Fatal(err)
	}
	if err := killed.WriteFile("temp_interrupted.txt", strings.NewReader("undo-me")); err != nil {
		t.Fatal(err)
	}
	killed.Close()

	// Release owner: recovers journal, drops state record, leaves workspace files untouched!
	ok, err := h.e.ReleaseLocalOwner(ctx, "addons/MyAddon/")
	if err != nil || !ok {
		t.Fatalf("ReleaseLocalOwner = %v, %v", ok, err)
	}
	if h.exists("temp_interrupted.txt") || txn.HasJournal(h.root) {
		t.Fatal("ReleaseLocalOwner did not recover journal")
	}
	if len(h.lock().Packages) != 0 {
		t.Fatalf("state still has packages: %+v", h.lock().Packages)
	}
	if h.read("addons/MyAddon/a.txt") != "addon-data" {
		t.Fatal("ReleaseLocalOwner must never touch workspace content files")
	}

	// Remote git package is NOT droppable.
	h.addLib("1.0.0", false)
	if err := h.e.Install(ctx, []string{libID}, OperationOptions{}); err != nil {
		t.Fatal(err)
	}
	if ok, err := h.e.ReleaseLocalOwner(ctx, "lib/"); err != nil || ok {
		t.Fatalf("remote package released: %v, %v", ok, err)
	}
	if len(h.lock().Packages) != 1 {
		t.Fatal("remote package record should remain")
	}

	// Local package owning files outside pathPrefix is NOT droppable.
	splitZip := filepath.Join(t.TempDir(), "split.zip")
	if err := os.WriteFile(splitZip, zipOf(
		"lip.toml", pkgJSON("example.com/split", "1.0.0",
			`"assets": [{"type": "self", "place": [{"src": "a.txt", "dest": "dirA/a.txt"}, {"src": "b.txt", "dest": "dirB/b.txt"}]}]`),
		"a.txt", "a", "b.txt", "b",
	), 0o644); err != nil {
		t.Fatal(err)
	}
	if err := h.e.Install(ctx, []string{splitZip}, OperationOptions{}); err != nil {
		t.Fatal(err)
	}
	if ok, err := h.e.ReleaseLocalOwner(ctx, "dirA/"); err != nil || ok {
		t.Fatalf("split package released: %v, %v", ok, err)
	}
}

func TestProtectedDirsPreventsPurgeAndEmptyDirCleanup(t *testing.T) {
	ctx := context.Background()
	dir := t.TempDir()
	e := engineAt(t, dir, newEngine(host.Host{Profile: host.Profile{
		Side:          "server",
		Platform:      "win-x64",
		ProtectedDirs: []string{"keepdir"},
	}}))

	pkgZip := filepath.Join(t.TempDir(), "pkg.zip")
	if err := os.WriteFile(pkgZip, zipOf(
		"lip.toml", pkgJSON("example.com/p", "1.0.0",
			`"assets": [{"type": "self", "place": [
				{"src": "a.txt", "dest": "keepdir/sub/a.txt"},
				{"src": "b.txt", "dest": "mods/sub/b.txt"}
			]}], "purge": ["keepdir/", "*/"]`),
		"a.txt", "a", "b.txt", "b",
	), 0o644); err != nil {
		t.Fatal(err)
	}
	if err := e.Install(ctx, []string{pkgZip}, OperationOptions{}); err != nil {
		t.Fatalf("Install: %v", err)
	}
	// Place an unowned sibling file inside keepdir/ to verify "keepdir/" purge does not delete it.
	if err := os.WriteFile(filepath.Join(dir, "keepdir", "keep.txt"), []byte("stay"), 0o644); err != nil {
		t.Fatal(err)
	}

	if err := e.Uninstall(ctx, []string{"example.com/p"}, OperationOptions{}); err != nil {
		t.Fatalf("Uninstall: %v", err)
	}
	// keepdir is protected: it stays and keep.txt stays.
	if _, err := os.Stat(filepath.Join(dir, "keepdir", "keep.txt")); err != nil {
		t.Fatalf("protected dir file deleted: %v", err)
	}
	// mods is NOT in ProtectedDirs here, so empty-dir cleanup / purge removes it!
	if _, err := os.Stat(filepath.Join(dir, "mods")); !os.IsNotExist(err) {
		t.Fatalf("unprotected mods dir should have been removed, stat err = %v", err)
	}

	// Even when keepdir becomes completely empty, uninstalling a package inside it keeps keepdir itself.
	_ = os.Remove(filepath.Join(dir, "keepdir", "keep.txt"))
	pkg2Zip := filepath.Join(t.TempDir(), "pkg2.zip")
	if err := os.WriteFile(pkg2Zip, zipOf(
		"lip.toml", pkgJSON("example.com/p2", "1.0.0", selfAsset("x.txt", "keepdir/x.txt")),
		"x.txt", "x",
	), 0o644); err != nil {
		t.Fatal(err)
	}
	if err := e.Install(ctx, []string{pkg2Zip}, OperationOptions{}); err != nil {
		t.Fatal(err)
	}
	if err := e.Uninstall(ctx, []string{"example.com/p2"}, OperationOptions{}); err != nil {
		t.Fatal(err)
	}
	if info, err := os.Stat(filepath.Join(dir, "keepdir")); err != nil || !info.IsDir() {
		t.Fatalf("protected dir was removed when emptied: %v", err)
	}
}

func TestLegacyWorldsReadableViaEnginePackages(t *testing.T) {
	ctx := context.Background()
	h := newHarness(t)
	legacy := `{
  "format": 4,
  "side": "server",
  "platform": "win-x64",
  "packages": [
    {
      "manifest": {
        "format": 4,
        "id": "example.com/legacy",
        "version": "1.0.0",
        "variants": {"": [{"side": "server", "platform": "win-x64"}]}
      },
      "variant": "",
      "explicit": true,
      "ref": "file:///tmp/w.zip",
      "files": [],
      "worlds": ["worlds/OldWorld"]
    }
  ]
}`
	if err := os.MkdirAll(filepath.Join(h.root, ".lip"), 0o755); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(filepath.Join(h.root, ".lip", "state.json"), []byte(legacy), 0o644); err != nil {
		t.Fatal(err)
	}

	pkgs, err := h.e.Packages(ctx)
	if err != nil || len(pkgs) != 1 {
		t.Fatalf("Packages = %+v, %v", pkgs, err)
	}
	if string(pkgs[0].AssetData["mcworld"]) != `{"worlds":["worlds/OldWorld"]}` {
		t.Fatalf("AssetData = %+v", pkgs[0].AssetData)
	}
	sf, err := packagefile.ReadState(h.root)
	if err != nil || len(sf.Packages) != 1 {
		t.Fatalf("ReadState = %+v, %v", sf, err)
	}
	if string(sf.Packages[0].AssetData["mcworld"]) != `{"worlds":["worlds/OldWorld"]}` {
		t.Fatalf("StatePackage.AssetData = %+v", sf.Packages[0].AssetData)
	}
	// Verify state.json read via pkgfile.LoadWorkspace too.
	lf, ok, err := pkgfile.LoadWorkspace(h.root)
	if err != nil || !ok || string(lf.Packages[0].AssetData["mcworld"]) != `{"worlds":["worlds/OldWorld"]}` {
		t.Fatalf("LoadWorkspace = %+v, %v, %v", lf, ok, err)
	}
}

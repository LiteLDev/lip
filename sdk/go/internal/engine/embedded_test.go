package engine

import (
	"context"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/host"
	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
)

// Embedded assets whose content is a file of the archive of the package itself
// (lip.toml(5), "Keys": src), delegated to host.AssetHandler.

const embeddedPkg = "example.com/embedded"

type fakeEmbeddedHandler struct{}

func (f *fakeEmbeddedHandler) Handles(assetType string) bool {
	return assetType == "mcpack" || assetType == "mcworld"
}

func (f *fakeEmbeddedHandler) PlanInstall(_ context.Context, req host.AssetPlanRequest) (*host.AssetPlanResult, error) {
	var writes []host.PlannedWrite
	for _, k := range req.Archive.Files() {
		key := k
		dest := req.AssetType + "/" + k
		writes = append(writes, host.PlannedWrite{
			Dest:          dest,
			SourceArchive: req.Archive,
			SourceKey:     &key,
			Owned:         req.AssetType != "mcworld",
			SkipIfExists:  req.AssetType == "mcworld",
		})
	}
	return &host.AssetPlanResult{Writes: writes}, nil
}

func (f *fakeEmbeddedHandler) FinalizeAssets(context.Context, host.AssetFinalizeRequest) ([]host.FileWrite, error) {
	return nil, nil
}

func (f *fakeEmbeddedHandler) ScanUnowned(context.Context, host.UnownedScanRequest) ([]host.AdoptedContent, error) {
	return nil, nil
}

func TestEmbeddedAssetsInstallViaAssetHandler(t *testing.T) {
	h := newHarness(t)
	h.setAssetHandler(&fakeEmbeddedHandler{})
	innerPack := zipOf("data.txt", "pack-data")
	innerWorld := zipOf("level.dat", "world-data")
	h.addZip("pack.zip",
		"lip.toml", pkgJSON(embeddedPkg, "1.0.0", `"assets": [
			{ "type": "mcpack", "src": "content/bp.mcpack" },
			{ "type": "mcworld", "src": "content/castle.mcworld" } ]`),
		"content/bp.mcpack", string(innerPack),
		"content/castle.mcworld", string(innerWorld))
	h.must(h.install("pack.zip"))

	if got := h.read("mcpack/data.txt"); got != "pack-data" {
		t.Errorf("mcpack/data.txt = %q", got)
	}
	if got := h.read("mcworld/level.dat"); got != "world-data" {
		t.Errorf("mcworld/level.dat = %q", got)
	}
	for _, rel := range []string{"content/bp.mcpack", "content/castle.mcworld"} {
		if h.exists(rel) {
			t.Errorf("%s was written as a file of the package", rel)
		}
	}
}

func TestEmbeddedAssetMissingFailsAndChangesNothing(t *testing.T) {
	h := newHarness(t)
	h.setAssetHandler(&fakeEmbeddedHandler{})
	h.addZip("pack.zip",
		"lip.toml", pkgJSON(embeddedPkg, "1.0.0", `"assets": [ { "type": "mcpack", "src": "missing.mcpack" } ]`))
	before := h.snapshot()
	err := h.install("pack.zip")
	if err == nil || !strings.Contains(err.Error(), "missing.mcpack") {
		t.Fatalf("err = %v", err)
	}
	if after := h.snapshot(); len(before) != len(after) {
		t.Error("the workspace changed")
	}
}

func TestEmbeddedAssetOfABarePackageFileFails(t *testing.T) {
	h := newHarness(t)
	h.setAssetHandler(&fakeEmbeddedHandler{})
	h.addFile("pack.toml", pkgJSON(embeddedPkg, "1.0.0", `"assets": [ { "type": "mcpack", "src": "p.mcpack" } ]`))
	if err := h.install("./pack.toml"); err == nil {
		t.Fatal("installed an embedded asset of a package file alone")
	}
}

func TestEmbeddedAssetWithoutHandlerFailsWithUnsupportedAsset(t *testing.T) {
	h := newHarness(t)
	h.addZip("pack.zip",
		"lip.toml", pkgJSON(embeddedPkg, "1.0.0", `"assets": [ { "type": "mcpack", "src": "p.mcpack" } ]`),
		"p.mcpack", string(zipOf("a.txt", "a")))
	err := h.install("pack.zip")
	if codeOf(err) != liperr.CodeUnsupportedAsset {
		t.Fatalf("codeOf(%v) = %q, want %q", err, codeOf(err), liperr.CodeUnsupportedAsset)
	}
}

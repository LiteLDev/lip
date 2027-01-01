package engine

import (
	"archive/zip"
	"bytes"
	"compress/flate"
	"context"
	"fmt"
	"io"
	"math/rand/v2"
	"os"
	"path/filepath"
	"slices"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/host"
)

// REQ-WKS-002: an operation that chooses a game does not keep an installed
// dependency of a remote repository that does not fit that game.
func TestChosenGameReplacesUnfitGitDependency(t *testing.T) {
	const newer = "example.com/newer"
	lib := func(version, game string) []string {
		return []string{"lip.toml", pkgJSON(libID, version, `"deps": { "minecraft": "`+game+`" }, `+
			selfAsset("lib.txt", "lib.txt")), "lib.txt", version}
	}
	for _, ref := range []string{"", "@1.0.0", "@branch:main"} {
		for _, op := range []string{"install", "update", "setup"} {
			t.Run(op+ref, func(t *testing.T) {
				h, _ := setupHarness(t)
				h.addTag(libID, "1.0.0", lib("1.0.0", "1.21.120")...)
				h.addTag(libID, "1.1.0", lib("1.1.0", "1.21.130")...)
				h.git.addBranch(libID, "main", lib("1.0.0", "1.21.120")...)
				for _, id := range []string{appID, newer} {
					name := filepath.Base(id) + ".txt"
					h.addTag(id, "1.0.0", "lip.toml", pkgJSON(id, "1.0.0", `"deps": { "`+libID+`": "^1.0.0" }, `+
						selfAsset(name, name)), name, id)
				}
				old, next := "1.21.120", "1.21.130"
				h.must(h.e.Setup(t.Context(), SetupRequest{Game: &old}, OperationOptions{}))
				h.must(h.install(libID + ref))
				h.must(h.install(appID))
				h.must(h.uninstall(libID))
				h.wantContent("lib.txt", "1.0.0")
				switch op {
				case "install":
					h.must(h.install("minecraft@"+next, newer))
				case "update":
					h.must(h.update("minecraft@"+next, appID))
				case "setup":
					h.must(h.e.Setup(t.Context(), SetupRequest{Game: &next}, OperationOptions{}))
				}
				equal(t, h.summary()[:2], []string{libID + "@1.1.0 dep", appID + "@1.0.0 explicit"})
			})
		}
	}
}

// REQ-WKS-002: an operation that chooses a game reuses a fitting dependency
// of a remote repository without reading that repository.
func TestChosenGameReusesFittingGitDependency(t *testing.T) {
	const newer = "example.com/newer"
	h, _ := setupHarness(t)
	h.addTag(libID, "1.0.0", "lip.toml", pkgJSON(libID, "1.0.0", `"deps": { "minecraft": "^1.21.0" }`))
	for _, id := range []string{appID, newer} {
		h.addTag(id, "1.0.0", "lip.toml", pkgJSON(id, "1.0.0", `"deps": { "`+libID+`": "*" }`))
	}
	old := "1.21.120"
	h.must(h.e.Setup(t.Context(), SetupRequest{Game: &old, ExtraRequests: []string{appID}}, OperationOptions{}))
	h.git.mu.Lock()
	h.git.listedRefs = nil
	h.git.mu.Unlock()
	h.must(h.install("minecraft@1.21.130", newer))
	if h.listedTags(libID) {
		t.Error("read the repository of a fitting installed dependency")
	}
	if !slices.Contains(h.summary(), libID+"@1.0.0 dep") {
		t.Errorf("packages = %v", h.summary())
	}
}

// The inner ZIP of an adopted directory uses the fastest deflate level.
func TestAdoptedDirectoryUsesFastestDeflate(t *testing.T) {
	h := newHarness(t)
	rng := rand.New(rand.NewPCG(1, 2))
	var b strings.Builder
	for range 4000 {
		fmt.Fprintf(&b, "entry %d = value %d\n", rng.IntN(500), rng.IntN(50))
	}
	content := b.String()
	h.addFile("custom/Widget/a.txt", content)
	h.addFile("custom/Widget/b.txt", content)
	h.setAssetHandler(&mockAssetHandler{handled: map[string]bool{},
		scanFn: func(context.Context, host.UnownedScanRequest) ([]host.AdoptedContent, error) {
			return []host.AdoptedContent{{ID: "levimc.internal/custom/widget", Version: "1.0.0", Label: "Widget",
				Manifest:    []byte(tomlFixture("lip.toml", pkgJSON("levimc.internal/custom/widget", "1.0.0", ""))),
				ContentPath: h.path("custom/Widget"), ContentFileName: "content/Widget.zip",
				Files: []string{"custom/Widget/a.txt", "custom/Widget/b.txt"}}}, nil
		}})
	if adopted, err := h.e.Adopt(t.Context()); err != nil || len(adopted) != 1 {
		t.Fatalf("Adopt = %v, %v", adopted, err)
	}
	stored, _ := filepath.Glob(h.path(".lip/local/*"))
	if len(stored) != 1 {
		t.Fatalf("stored = %v", stored)
	}
	outer, err := os.ReadFile(stored[0])
	h.must(err)
	zr, err := zip.NewReader(bytes.NewReader(outer), int64(len(outer)))
	h.must(err)
	f, err := zr.Open("content/Widget.zip")
	h.must(err)
	inner, err := io.ReadAll(f)
	h.must(err)
	ir, err := zip.NewReader(bytes.NewReader(inner), int64(len(inner)))
	h.must(err)

	var want bytes.Buffer
	fw, err := flate.NewWriter(&want, flate.BestSpeed)
	h.must(err)
	_, err = fw.Write([]byte(content))
	h.must(err)
	h.must(fw.Close())
	if len(ir.File) != 2 {
		t.Fatalf("%d inner files", len(ir.File))
	}
	for _, file := range ir.File {
		raw, err := file.OpenRaw()
		h.must(err)
		got, err := io.ReadAll(raw)
		h.must(err)
		if file.Method != zip.Deflate || !bytes.Equal(got, want.Bytes()) {
			t.Errorf("%s: method %d, %d compressed bytes, want %d", file.Name, file.Method, len(got), want.Len())
		}
	}
}

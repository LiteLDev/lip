package engine

import (
	"context"
	"slices"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
	"github.com/LiteLDev/lip/sdk/go/internal/versions"
)

func setupHarness(t *testing.T) (*harness, *stubGame) {
	t.Helper()
	h := newHarness(t)
	game := &stubGame{}
	h.e.host.Profile.Side = "server"
	h.e.host.GameProvider = game
	h.e.host.Confirmer = testConfirmer{}

	// Serve bds game builds list and LeviLamina catalogue file.
	h.addDownload("https://levimc.org/api/v5/mc/bds/versions/index.json", []byte(`{
		"server/win-x64": ["1.21.130.4", "1.21.120.2"],
		"server/linux-x64": ["1.21.130.2", "1.21.120.1"]
	}`))
	h.addDownload("https://levimc.org/api/v5/mods/"+loaderSourceID+"/index.json", []byte(`{
		"id": "`+loaderSourceID+`",
		"versions": [
			{"version": "2.0.0", "format": 4, "variants": {"": [{"side": "server", "platform": "win-x64", "deps": {"github.com/LiteLDev/minecraft": "1.21.130"}}]}},
			{"version": "1.0.0", "format": 4, "variants": {"": [{"side": "server", "platform": "win-x64", "deps": {"github.com/LiteLDev/minecraft": "1.21.120"}}]}}
		]
	}`))

	// LeviLamina git repository tags 1.0.0 (for 1.21.120) and 2.0.0 (for 1.21.130).
	h.addTag(loaderSourceID, "1.0.0", "lip.toml", pkgJSON(loaderSourceID, "1.0.0",
		`"deps": { "github.com/LiteLDev/minecraft": "1.21.120" }, `+selfAsset("ll.txt", "ll.txt")),
		"ll.txt", "LL 1.0.0")
	h.addTag(loaderSourceID, "2.0.0", "lip.toml", pkgJSON(loaderSourceID, "2.0.0",
		`"deps": { "github.com/LiteLDev/minecraft": "1.21.130" }, `+selfAsset("ll.txt", "ll.txt")),
		"ll.txt", "LL 2.0.0")

	// Kept mod that only works on LL 1.x (becomes LeftOut when upgrading to 1.21.130 / LL 2.0.0).
	h.addTag("example.com/oldmod", "1.0.0", "lip.toml", pkgJSON("example.com/oldmod", "1.0.0",
		`"deps": { "`+loaderSourceID+`": "^1.0.0" }, `+selfAsset("old.txt", "old.txt")),
		"old.txt", "old")

	// Kept mod that has versions for both LL 1.x and LL 2.x (upgraded during setup).
	h.addTag("example.com/compatmod", "1.0.0", "lip.toml", pkgJSON("example.com/compatmod", "1.0.0",
		`"deps": { "`+loaderSourceID+`": "^1.0.0" }, `+selfAsset("c.txt", "c.txt")),
		"c.txt", "compat-1")
	h.addTag("example.com/compatmod", "2.0.0", "lip.toml", pkgJSON("example.com/compatmod", "2.0.0",
		`"deps": { "`+loaderSourceID+`": "^2.0.0" }, `+selfAsset("c.txt", "c.txt")),
		"c.txt", "compat-2")

	// Extra mod for LL 2.x.
	h.addTag("example.com/extramod", "1.0.0", "lip.toml", pkgJSON("example.com/extramod", "1.0.0",
		`"deps": { "`+loaderSourceID+`": "^2.0.0" }, `+selfAsset("e.txt", "e.txt")),
		"e.txt", "extra")

	return h, game
}

func TestSetupOmittedGameNoLoader(t *testing.T) {
	ctx := context.Background()
	h, game := setupHarness(t)

	plan, err := h.e.PlanSetup(ctx, SetupRequest{})
	if err != nil {
		t.Fatalf("PlanSetup: %v", err)
	}
	if len(plan.LeftOut) != 0 || len(plan.Packages) != 1 || plan.Packages[0].Game == nil || plan.Packages[0].Game.Build != "1.21.130.4" {
		t.Fatalf("unexpected plan: %+v", plan)
	}
	if len(game.installed) != 0 || h.hasLock() {
		t.Fatal("PlanSetup modified workspace")
	}

	if err := h.e.Setup(ctx, SetupRequest{}, OperationOptions{}); err != nil {
		t.Fatalf("Setup: %v", err)
	}
	if !slices.Equal(game.installed, []string{"1.21.130.4 windows"}) {
		t.Fatalf("installed games = %v", game.installed)
	}
	h.assertRecordedGame("1.21.130.4", "windows")
}

func TestSetupOmittedGameWithLoaderAndExtraRequests(t *testing.T) {
	ctx := context.Background()
	h, game := setupHarness(t)

	req := SetupRequest{
		Loader:        true,
		ExtraRequests: []string{"example.com/extramod"},
	}
	if err := h.e.Setup(ctx, req, OperationOptions{}); err != nil {
		t.Fatalf("Setup: %v", err)
	}
	if !slices.Equal(game.installed, []string{"1.21.130.4 windows"}) {
		t.Fatalf("installed games = %v", game.installed)
	}
	if h.read("ll.txt") != "LL 2.0.0" || h.read("e.txt") != "extra" {
		t.Fatalf("files: ll=%q extra=%q", h.read("ll.txt"), h.read("e.txt"))
	}
}

func TestSetupExplicitLoaderVersionChoosesGame(t *testing.T) {
	ctx := context.Background()
	h, game := setupHarness(t)

	lv := "1.0.0"
	if err := h.e.Setup(ctx, SetupRequest{Loader: true, LoaderVersion: &lv}, OperationOptions{}); err != nil {
		t.Fatalf("Setup: %v", err)
	}
	if !slices.Equal(game.installed, []string{"1.21.120.2 windows"}) {
		t.Fatalf("installed games = %v", game.installed)
	}
	if h.read("ll.txt") != "LL 1.0.0" {
		t.Fatalf("ll.txt = %q", h.read("ll.txt"))
	}
}

func TestSetupPlanLeftOutAndAtomicUpgrade(t *testing.T) {
	ctx := context.Background()
	h, game := setupHarness(t)

	// Start on 1.21.120 with LL 1.0.0, oldmod 1.0.0, and compatmod 1.0.0.
	g120 := "1.21.120"
	if err := h.e.Setup(ctx, SetupRequest{
		Game:          &g120,
		Loader:        true,
		ExtraRequests: []string{"example.com/oldmod", "example.com/compatmod"},
	}, OperationOptions{}); err != nil {
		t.Fatalf("initial Setup: %v", err)
	}
	if h.read("old.txt") != "old" || h.read("c.txt") != "compat-1" || h.read("ll.txt") != "LL 1.0.0" {
		t.Fatal("initial state mismatch")
	}

	// Plan upgrade to 1.21.130 + loader + extramod: oldmod must be in LeftOut, compatmod upgraded to 2.0.0!
	confirmCalled := false
	h.e.host.Confirmer = testConfirmer{
		game: func(*versions.GameVersion, versions.GameVersion) bool {
			confirmCalled = true
			return true
		},
	}
	g130 := "1.21.130"
	upReq := SetupRequest{
		Game:          &g130,
		Loader:        true,
		ExtraRequests: []string{"example.com/extramod"},
	}
	plan, err := h.e.PlanSetup(ctx, upReq)
	if err != nil {
		t.Fatalf("PlanSetup upgrade: %v", err)
	}
	if confirmCalled {
		t.Fatal("PlanSetup must not call Confirmer")
	}
	if !slices.Equal(plan.LeftOut, []string{"example.com/oldmod"}) {
		t.Fatalf("LeftOut = %v, want [example.com/oldmod]", plan.LeftOut)
	}
	// Workspace must still be untouched after PlanSetup.
	if h.read("old.txt") != "old" || h.read("c.txt") != "compat-1" {
		t.Fatal("PlanSetup modified workspace")
	}

	// DryRun Setup must also not call Confirmer or modify workspace.
	if err := h.e.Setup(ctx, upReq, OperationOptions{DryRun: true}); err != nil {
		t.Fatalf("DryRun Setup: %v", err)
	}
	if confirmCalled || h.read("old.txt") != "old" {
		t.Fatal("DryRun Setup called Confirmer or modified workspace")
	}

	// Real Setup asks ConfirmGame, drops LeftOut without prompting, upgrades compatmod, installs extramod.
	if err := h.e.Setup(ctx, upReq, OperationOptions{}); err != nil {
		t.Fatalf("Setup upgrade: %v", err)
	}
	if !confirmCalled {
		t.Fatal("Setup did not call ConfirmGame")
	}
	if h.exists("old.txt") {
		t.Fatal("oldmod was not uninstalled")
	}
	if h.read("c.txt") != "compat-2" || h.read("ll.txt") != "LL 2.0.0" || h.read("e.txt") != "extra" {
		t.Fatalf("after upgrade: c=%q ll=%q e=%q", h.read("c.txt"), h.read("ll.txt"), h.read("e.txt"))
	}
	if len(game.installed) != 2 || game.installed[1] != "1.21.130.4 windows" {
		t.Fatalf("installed games = %v", game.installed)
	}

	// Re-running Setup for same game & loader does not reinstall game or packages.
	confirmCalled = false
	if err := h.e.Setup(ctx, SetupRequest{Game: &g130, Loader: true}, OperationOptions{}); err != nil {
		t.Fatalf("idempotent Setup: %v", err)
	}
	if confirmCalled || len(game.installed) != 2 {
		t.Fatalf("idempotent Setup reinstalled game: confirmCalled=%v installed=%v", confirmCalled, game.installed)
	}
}

func TestSetupLinuxWithLoaderAndDeclinedGameFail(t *testing.T) {
	ctx := context.Background()
	h, game := setupHarness(t)

	// Linux + Loader fails with ERR_PKG_INVALID_ARGUMENT before changing anything.
	if err := h.e.Setup(ctx, SetupRequest{Build: "linux", Loader: true}, OperationOptions{}); liperr.CodeOf(err) != liperr.CodeInvalidArgument {
		t.Fatalf("linux+loader code = %q, err = %v", liperr.CodeOf(err), err)
	}
	if len(game.installed) != 0 {
		t.Fatal("linux+loader installed game")
	}

	// Declined game fails with ERR_PKG_GAME_VERSION_UNSUPPORTED before changing anything.
	h.e.host.Confirmer = testConfirmer{
		game: func(*versions.GameVersion, versions.GameVersion) bool { return false },
	}
	if err := h.e.Setup(ctx, SetupRequest{Loader: true}, OperationOptions{}); liperr.CodeOf(err) != liperr.CodeGameVersionUnsupported {
		t.Fatalf("declined game code = %q, err = %v", liperr.CodeOf(err), err)
	}
	if len(game.installed) != 0 || h.hasLock() {
		t.Fatal("declined Setup modified workspace")
	}
}

func TestSetupRemoveLoader(t *testing.T) {
	ctx := context.Background()
	h, _ := setupHarness(t)

	if err := h.e.Setup(ctx, SetupRequest{Loader: true, ExtraRequests: []string{"example.com/extramod"}}, OperationOptions{}); err != nil {
		t.Fatalf("initial Setup: %v", err)
	}
	plan, err := h.e.PlanSetup(ctx, SetupRequest{Loader: false})
	if err != nil {
		t.Fatalf("PlanSetup no-loader: %v", err)
	}
	if !slices.Equal(plan.LeftOut, []string{"example.com/extramod"}) {
		t.Fatalf("LeftOut = %v, want [example.com/extramod]", plan.LeftOut)
	}
	if err := h.e.Setup(ctx, SetupRequest{Loader: false}, OperationOptions{}); err != nil {
		t.Fatalf("Setup no-loader: %v", err)
	}
	if h.exists("ll.txt") || h.exists("e.txt") {
		t.Fatal("loader or loader-dependent mod still exists")
	}
}

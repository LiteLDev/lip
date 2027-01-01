package engine

import (
	"context"
	"path/filepath"
	"slices"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/host"
	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/versions"
)

// Tests of the dependency kinds (protocol/lip-package.7.scd, "Dependency
// kinds"): the game (minecraft, and its legacy alias bds) set up by the
// host, never read from a repository and never removed; every other
// package, those of LiteLDev included, from its git version tags.

const leviLaminaID = "github.com/LiteLDev/LeviLamina"

// gameWorkspace is a server workspace without a game, whose host sets up
// the game (stubGame), with the builds list of levimc.org and LeviLamina's
// repository, tagged 1.0.0 and 1.1.0. It returns the path of a local
// package directory whose entry depends on the game with gameKey and on
// LeviLamina by its short key.
func gameWorkspace(t *testing.T, gameKey string) (*harness, *stubGame, string) {
	h := newHarness(t)
	game := &stubGame{}
	h.e.host.GameProvider = game
	h.e.host.Confirmer = testConfirmer{} // agrees to every game
	h.addDownload(levimcAPI+"mc/bds/versions/index.json", []byte(`{ "server/win-x64": [ "1.21.120.4",`+
		` "1.21.130.3", "1.21.130.4", "1.21.131.1" ], "server/linux-x64": [ "1.21.130.2" ] }`))
	for _, v := range []string{"1.0.0", "1.1.0"} {
		h.addTag(leviLaminaID, v, "lip.toml", pkgJSON(leviLaminaID, v, selfAsset("ll.txt", "ll.txt")),
			"ll.txt", "LeviLamina "+v)
	}
	file := h.path("../pkg/lip.toml")
	h.writeOutside(file, tomlFixture("lip.toml", pkgJSON("example.com/servermod", "1.0.0",
		`"deps": { "`+gameKey+`": "1.21.130", "LeviLamina": "*" }, `+selfAsset("m.txt", "m.txt"))))
	h.writeOutside(h.path("../pkg/m.txt"), "mod")
	return h, game, filepath.Dir(file)
}

// assertNoGameRepository fails when the repositories of the game were read,
// or levimc.org was asked for anything but the builds of the game.
func (h *harness) assertNoGameRepository() {
	h.t.Helper()
	h.git.mu.Lock()
	listed := slices.Clone(h.git.listedRefs)
	h.git.mu.Unlock()
	for _, l := range listed {
		lower := strings.ToLower(l)
		if strings.Contains(lower, "liteldev/minecraft") || strings.Contains(lower, "liteldev/bds") {
			h.t.Fatalf("read the repository of the game: %s", l)
		}
	}
	h.mu.Lock()
	defer h.mu.Unlock()
	for _, u := range h.requested {
		lower := strings.ToLower(u)
		if strings.Contains(lower, "liteldev/minecraft") || strings.Contains(lower, "liteldev/bds") ||
			strings.HasPrefix(u, levimcAPI+"mods/") {
			h.t.Fatalf("requested %s", u)
		}
	}
}

// assertRecordedGame checks the game that the state file records.
func (h *harness) assertRecordedGame(build, hint string) {
	h.t.Helper()
	lf, ok, err := pkgfile.LoadWorkspace(h.e.dir)
	if err != nil || !ok {
		h.t.Fatalf("state file: %v, %v", ok, err)
	}
	if lf.Game == nil || lf.Game.Build != build || lf.Game.BuildHint != hint {
		h.t.Fatalf("the state file records the game %+v, want %s", lf.Game, build)
	}
}

// plannedStrings are the entries of a plan as "<identity>@<version> <action>".
func plannedStrings(plan []PlannedPackage) []string {
	var out []string
	for _, p := range plan {
		out = append(out, p.Identity+"@"+p.Version+" "+string(p.Action))
	}
	return out
}

// listedTags reports whether the version tags of a repository were listed.
func (h *harness) listedTags(spec string) bool {
	h.git.mu.Lock()
	defer h.git.mu.Unlock()
	return slices.Contains(h.git.listedRefs, repoURL(spec)+" refs/tags/v")
}

func TestDryRunAsksTheHostForTheGameAndResolvesLeviLaminaFromGitTags(t *testing.T) {
	for _, key := range []string{"minecraft", "bds", pkgmodel.MinecraftID, pkgmodel.BDSID} {
		t.Run(key, func(t *testing.T) {
			h, game, file := gameWorkspace(t, key)
			plan, err := h.e.Plan(context.Background(), []string{file}, false)
			h.must(err)
			if game.asked == 0 {
				t.Fatal("the host was not asked for the game")
			}
			if len(game.installed) != 0 {
				t.Fatalf("a dry run installed the game: %v", game.installed)
			}
			want := []string{pkgmodel.MinecraftID + "@1.21.130-patch.4 install",
				leviLaminaID + "@1.1.0 install", "example.com/servermod@1.0.0 install"}
			if got := plannedStrings(plan); !slices.Equal(got, want) {
				t.Fatalf("planned %v, want %v", got, want)
			}
			if g := plan[0].Game; g == nil || g.Build != "1.21.130.4" || g.Release != "1.21.130" ||
				g.Patch == nil || *g.Patch != "1.21.130-patch.4" {
				t.Fatalf("game %+v", g)
			}
			if !h.listedTags(leviLaminaID) {
				t.Fatal("the versions of LeviLamina did not come from its git tags")
			}
			h.assertNoGameRepository()
			if h.exists("ll.txt") || h.hasLock() {
				t.Fatal("the dry run changed the workspace")
			}

			// The install sets up the game before the transaction.
			h.must(h.install(file))
			if want := []string{"1.21.130.4 "}; !slices.Equal(game.installed, want) {
				t.Fatalf("installed %v, want %v", game.installed, want)
			}
			if h.read("ll.txt") != "LeviLamina 1.1.0" {
				t.Fatalf("ll.txt = %q", h.read("ll.txt"))
			}
			for _, p := range h.packages() {
				if isGameID(p.ID) {
					t.Fatalf("recorded the game as a package: %v", h.summary())
				}
			}
			h.assertRecordedGame("1.21.130.4", "")

			// Uninstalling every package leaves the game.
			h.must(h.uninstall("example.com/servermod"))
			if len(h.packages()) != 0 {
				t.Fatalf("left %v", h.summary())
			}
			if game.build != "1.21.130.4" || len(game.installed) != 1 {
				t.Fatalf("the game is %q, installed %v", game.build, game.installed)
			}
			h.assertRecordedGame("1.21.130.4", "")
			h.assertNoGameRepository()
		})
	}
}

func TestBuildHintOfBdsIsThatOfMinecraft(t *testing.T) {
	var plans [][]PlannedPackage
	for _, key := range []string{"bds#linux", "minecraft#linux"} {
		h, game, file := gameWorkspace(t, key)
		plan, err := h.e.Plan(context.Background(), []string{file}, false)
		h.must(err)
		plans = append(plans, plan)
		h.must(h.install(file))
		if want := []string{"1.21.130.2 linux"}; !slices.Equal(game.installed, want) {
			t.Fatalf("%s: installed %v, want %v", key, game.installed, want)
		}
		h.assertRecordedGame("1.21.130.2", "linux")
		h.assertNoGameRepository()
	}
	if !slices.Equal(plannedStrings(plans[0]), plannedStrings(plans[1])) ||
		plans[0][0].Game.Build != plans[1][0].Game.Build ||
		plans[0][0].Game.BuildHint != plans[1][0].Game.BuildHint ||
		plans[0][0].Game.BuildHint != "linux" {
		t.Fatalf("bds#linux planned %+v, minecraft#linux %+v", plans[0], plans[1])
	}
}

func TestDeclinedGameChangesNothing(t *testing.T) {
	h, game, file := gameWorkspace(t, "minecraft")
	var asked []string
	h.e.host.Confirmer = testConfirmer{game: func(current *versions.GameVersion, wanted versions.GameVersion) bool {
		patch := wanted.Release
		if wanted.Patch != nil {
			patch = *wanted.Patch
		}
		asked = append(asked, wanted.Build+" "+patch)
		return current != nil
	}}
	err := h.install(file)
	if codeOf(err) != liperr.CodeGameVersionUnsupported {
		t.Fatalf("err = %v", err)
	}
	if want := []string{"1.21.130.4 1.21.130-patch.4"}; !slices.Equal(asked, want) {
		t.Fatalf("asked %v, want %v", asked, want)
	}
	if len(game.installed) != 0 || h.exists("ll.txt") || h.hasLock() {
		t.Fatal("a declined game changed the workspace")
	}
}

func TestInstalledGameSatisfiesOrRejects(t *testing.T) {
	h, game, file := gameWorkspace(t, "minecraft")
	game.build = "1.21.130.3"
	h.must(h.install(file))
	if len(game.installed) != 0 {
		t.Fatalf("changed a game that satisfies the dependency: %v", game.installed)
	}

	h, game, file = gameWorkspace(t, "bds")
	game.build = "1.21.120.4"
	err := h.install(file)
	if err == nil || !strings.Contains(formatError(err), "needs Minecraft 1.21.130") {
		t.Fatalf("err = %v", err)
	}
	// Requesting the game with the package changes it first.
	h.must(h.install("minecraft@1.21.130", file))
	if want := []string{"1.21.130.4 "}; !slices.Equal(game.installed, want) {
		t.Fatalf("installed %v, want %v", game.installed, want)
	}
}

func TestInvalidVariantsOfTheGame(t *testing.T) {
	for _, key := range []string{"minecraft#client", "bds#client"} {
		h, game, file := gameWorkspace(t, key)
		// The package file names the game with a variant that is not a
		// build, so it is not valid.
		if err := h.install(file); err == nil || !strings.Contains(formatError(err), "is not valid") {
			t.Fatalf("%s: err = %v", key, err)
		}
		if err := h.install(key + "@1.21.130"); err == nil {
			t.Fatalf("%s: requested an invalid variant of the game", key)
		}
		if len(game.installed) != 0 {
			t.Fatalf("%s: installed %v", key, game.installed)
		}
	}
}

func TestChangingTheGameChecksTheInstalledPackages(t *testing.T) {
	h, game, file := gameWorkspace(t, "minecraft")
	h.must(h.install(file))
	err := h.install("minecraft@1.21.120")
	if err == nil || codeOf(err) != liperr.CodeVersionNotFound {
		t.Fatalf("err = %v", err)
	}
	if want := []string{"1.21.130.4 "}; !slices.Equal(game.installed, want) {
		t.Fatalf("installed %v, want %v", game.installed, want)
	}
	h.must(h.update("minecraft@1.21.130-patch.3"))
	if want := []string{"1.21.130.4 ", "1.21.130.3 "}; !slices.Equal(game.installed, want) {
		t.Fatalf("installed %v, want %v", game.installed, want)
	}
}

func TestGameStaysRecordedWhenThePackagesFail(t *testing.T) {
	h, game, _ := gameWorkspace(t, "minecraft")
	file := h.path("../failing/lip.toml")
	h.writeOutside(file, tomlFixture("lip.toml", pkgJSON("example.com/failing", "1.0.0",
		`"deps": { "minecraft": "1.21.130" }, "hooks": { "pre_install": [ "fail" ] }, `+
			selfAsset("f.txt", "f.txt"))))
	h.writeOutside(h.path("../failing/f.txt"), "f")
	h.failing["fail"] = true
	if err := h.install(filepath.Dir(file)); err == nil || h.ran("fail") != 1 {
		t.Fatalf("the install did not fail in its hook: %v", err)
	}
	if want := []string{"1.21.130.4 "}; !slices.Equal(game.installed, want) {
		t.Fatalf("installed %v, want %v", game.installed, want)
	}
	h.assertRecordedGame("1.21.130.4", "")
	if len(h.packages()) != 0 || h.exists("f.txt") {
		t.Fatalf("the failed install left %v", h.summary())
	}
}

func TestWithoutConfirmerNoGameIsInstalled(t *testing.T) {
	h, game, file := gameWorkspace(t, "minecraft")
	h.e.host.Confirmer = nil // host.Unattended
	err := h.install(file)
	if codeOf(err) != liperr.CodeGameVersionUnsupported || len(game.installed) != 0 || h.hasLock() {
		t.Fatalf("install = %v, installed %v", err, game.installed)
	}
	if yes, _ := host.Unattended.ConfirmHooks(context.Background(), nil); !yes {
		t.Fatal("Unattended declined hook commands")
	}
}

func TestPlanEntriesReplaceMarkAndUninstall(t *testing.T) {
	h := newHarness(t)
	const lib, app = "example.com/lib", "example.com/app"
	h.addTag(lib, "1.0.0", "lip.toml", pkgJSON(lib, "1.0.0", selfAsset("l.txt", "l.txt")), "l.txt", "l")
	h.addTag(app, "1.0.0", "lip.toml", pkgJSON(app, "1.0.0", `"deps": { "`+lib+`": "*" }, `+
		selfAsset("a.txt", "a.txt")), "a.txt", "a1")
	h.must(h.install(app))

	plan, err := h.e.Plan(context.Background(), []string{lib}, false)
	h.must(err)
	if got, want := plannedStrings(plan), []string{lib + "@1.0.0 mark"}; !slices.Equal(got, want) {
		t.Fatalf("planned %v, want %v", got, want)
	}

	h.addTag(app, "2.0.0", "lip.toml", pkgJSON(app, "2.0.0", selfAsset("a.txt", "a.txt")), "a.txt", "a2")
	plan, err = h.e.Plan(context.Background(), []string{app}, true)
	h.must(err)
	if got, want := plannedStrings(plan), []string{lib + "@1.0.0 uninstall", app + "@2.0.0 replace"}; !slices.Equal(got, want) {
		t.Fatalf("planned %v, want %v", got, want)
	}
	if h.read("a.txt") != "a1" {
		t.Fatal("Plan changed the workspace")
	}
}

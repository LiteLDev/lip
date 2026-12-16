package engine

import (
	"context"
	"slices"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
)

// Tests of the dependency kinds (prot/lip-package.7.scd, "Dependency
// kinds"): the game (minecraft, and its legacy alias bds) set up by the
// host, and the versions of the packages of LiteLDev read from levimc.org
// only.

const leviLaminaID = "github.com/LiteLDev/LeviLamina"

// gameWorkspace is a server workspace without a game, whose host sets up
// the game (stubGame), with the builds list of levimc.org, the catalogue file
// of LeviLamina listing 1.0.0 and 1.1.0, and LeviLamina's repository, which
// has a tag v9.9.9 that the catalogue does not list. It returns the path of
// a local package file whose entry depends on the game with gameKey and on
// LeviLamina by its short key.
func gameWorkspace(t *testing.T, gameKey string) (*harness, *stubGame, string) {
	h := newHarness(t)
	game := &stubGame{}
	h.e.opts.Game = game
	h.addDownload(levimcAPI+"mc/bds/versions/index.json", []byte(`{ "server/win-x64": [ "1.21.120.4",`+
		` "1.21.130.3", "1.21.130.4", "1.21.131.1" ], "server/linux-x64": [ "1.21.130.2" ] }`))
	h.addDownload(levimcAPI+"mods/"+leviLaminaID+"/index.json", []byte(`{ "id": "`+leviLaminaID+`",`+
		` "versions": [ { "version": "1.0.0" }, { "version": "1.1.0" }, { "version": "not a version" } ] }`))
	for _, v := range []string{"1.0.0", "1.1.0", "9.9.9"} {
		h.addTag(leviLaminaID, v, "lip.toml", pkgJSON(leviLaminaID, v, selfAsset("ll.txt", "ll.txt")),
			"ll.txt", "LeviLamina "+v)
	}
	file := h.path("../pkg/lip.toml")
	h.writeOutside(file, tomlFixture("lip.toml", pkgJSON("example.com/servermod", "1.0.0",
		`"deps": { "`+gameKey+`": "1.21.130", "LeviLamina": "*" }`)))
	return h, game, file
}

// assertNoVersionListOfLiteLDev fails when a repository of LiteLDev was
// asked for its tags, or the repositories of the game for anything.
func (h *harness) assertNoVersionListOfLiteLDev() {
	h.t.Helper()
	h.git.mu.Lock()
	listed := slices.Clone(h.git.listedRefs)
	h.git.mu.Unlock()
	for _, l := range listed {
		lower := strings.ToLower(l)
		if strings.Contains(lower, "liteldev/minecraft") || strings.Contains(lower, "liteldev/bds") {
			h.t.Fatalf("read the repository of the game: %s", l)
		}
		if strings.Contains(lower, "/liteldev/") && strings.HasSuffix(l, " refs/tags/v") {
			h.t.Fatalf("listed the version tags of a repository of LiteLDev: %s", l)
		}
	}
	h.mu.Lock()
	defer h.mu.Unlock()
	for _, u := range h.requested {
		if strings.Contains(strings.ToLower(u), "github.com/liteldev/") && strings.Contains(u, "info/refs") {
			h.t.Fatalf("requested %s", u)
		}
	}
}

func (h *harness) wasRequested(url string) bool {
	h.mu.Lock()
	defer h.mu.Unlock()
	return slices.Contains(h.requested, url)
}

func TestDryRunAsksTheHostForTheGameAndReadsLiteLDevVersionsFromLevimc(t *testing.T) {
	for _, key := range []string{"minecraft", "bds", pkgmodel.MinecraftID, pkgmodel.BDSID} {
		t.Run(key, func(t *testing.T) {
			h, game, file := gameWorkspace(t, key)
			plan, err := h.e.Plan(context.Background(), false, []string{file})
			h.must(err)
			if game.asked == 0 {
				t.Fatal("the host was not asked for the game")
			}
			if len(game.installed) != 0 {
				t.Fatalf("a dry run installed the game: %v", game.installed)
			}
			if plan.Game == nil || plan.Game.Uninstall || plan.Game.Version != "1.21.130.4" {
				t.Fatalf("game %+v, want 1.21.130.4", plan.Game)
			}
			var got []string
			for _, p := range plan.Packages {
				got = append(got, p.Identity+"@"+p.Version)
			}
			if want := []string{leviLaminaID + "@1.1.0", "example.com/servermod@1.0.0"}; !slices.Equal(got, want) {
				t.Fatalf("planned %v, want %v", got, want)
			}
			if !h.wasRequested(levimcAPI + "mods/" + leviLaminaID + "/index.json") {
				t.Fatal("the versions of LeviLamina were not read from levimc.org")
			}
			h.assertNoVersionListOfLiteLDev()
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
			h.assertNoVersionListOfLiteLDev()
		})
	}
}

func TestBdsVariantIsABuildHint(t *testing.T) {
	h, game, file := gameWorkspace(t, "bds#linux")
	h.must(h.install(file))
	if want := []string{"1.21.130.2 linux"}; !slices.Equal(game.installed, want) {
		t.Fatalf("installed %v, want %v", game.installed, want)
	}
	h.assertNoVersionListOfLiteLDev()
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
	if err == nil || !strings.Contains(FormatError(err), "needs Minecraft 1.21.130") {
		t.Fatalf("err = %v", err)
	}
	// Requesting the game with the package changes it first.
	h.must(h.install("minecraft@1.21.130", file))
	if want := []string{"1.21.130.4 "}; !slices.Equal(game.installed, want) {
		t.Fatalf("installed %v, want %v", game.installed, want)
	}
}

func TestLiteLDevPackageWithoutCatalogueFileHasNoVersions(t *testing.T) {
	h := newHarness(t)
	h.addTag("github.com/LiteLDev/Unlisted", "1.0.0", "lip.toml",
		pkgJSON("github.com/LiteLDev/Unlisted", "1.0.0", ""))
	h.notListed = append(h.notListed, levimcAPI+"mods/github.com/LiteLDev/Unlisted/index.json")
	err := h.install("Unlisted")
	if err == nil || CodeOf(err) != CodeVersionNotFound {
		t.Fatalf("err = %v (code %q)", err, CodeOf(err))
	}
	h.assertNoVersionListOfLiteLDev()
}

func TestInvalidVariantsOfTheGame(t *testing.T) {
	for _, key := range []string{"minecraft#client", "bds#client"} {
		h, game, file := gameWorkspace(t, key)
		if err := h.install(file); err == nil || !strings.Contains(FormatError(err), "is invalid") {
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
	if err == nil || CodeOf(err) != CodeVersionNotFound {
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

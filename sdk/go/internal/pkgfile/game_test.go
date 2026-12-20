package pkgfile

import (
	"path/filepath"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
)

// Tests of the game in the state file (protocol/state.json.5.scd, game) and of
// the packages of the server of earlier versions
// (protocol/lip-compatibility.7.scd, "Packages of the server").

func TestGameRoundTripsAndIsLeftOutWhenNone(t *testing.T) {
	root := t.TempDir()
	lf := lockOf(gitPackage(t, "github.com/a/b"))
	lf.Game = &pkgmodel.LockedGame{Build: "1.21.130.4", BuildHint: "linux"}
	if err := SaveWorkspace(root, lf); err != nil {
		t.Fatal(err)
	}
	text := readFile(t, pkgPath(root))
	if !strings.Contains(text, `"game"`) || !strings.Contains(text, `"build_hint": "linux"`) {
		t.Fatalf("written:\n%s", text)
	}
	if got := mustLoad(t, root); got.Game == nil || *got.Game != *lf.Game || len(got.Packages) != 1 {
		t.Fatalf("loaded %+v", got)
	}

	lf.Game = &pkgmodel.LockedGame{Build: "1.21.130.4"}
	if err := SaveWorkspace(root, lf); err != nil {
		t.Fatal(err)
	}
	if text := readFile(t, pkgPath(root)); strings.Contains(text, "build_hint") {
		t.Fatalf("an empty build hint was written:\n%s", text)
	}
	lf.Game = nil
	if err := SaveWorkspace(root, lf); err != nil {
		t.Fatal(err)
	}
	if text := readFile(t, pkgPath(root)); strings.Contains(text, `"game"`) {
		t.Fatalf("no game was written as one:\n%s", text)
	}
}

func TestInvalidGame(t *testing.T) {
	for _, c := range []struct{ side, game, cause string }{
		{"server", `"1.21.130.4"`, `"game" is string`},
		{"server", `{}`, "game.build is missing"},
		{"server", `{ "build": "latest" }`, `game.build is "latest"`},
		{"server", `{ "build": "1.21.130.4", "build_hint": "mac" }`, `game.build_hint is "mac"`},
		{"server", `{ "build": "1.21.130.4", "build_hint": 1 }`, "game.build_hint is number"},
		{"client", `{ "build": "1.21.130.4", "build_hint": "windows" }`, "the game of an instance"},
	} {
		root := t.TempDir()
		writeFile(t, pkgPath(root), `{ "format": 4, "side": "`+c.side+`", "platform": "win-x64", "game": `+
			c.game+`, "packages": [] }`)
		_, _, err := LoadWorkspace(root)
		if err == nil || !strings.Contains(errorChain(err), c.cause) {
			t.Errorf("%s: %v, want a cause with %q", c.game, err, c.cause)
		}
	}
	lf := lockOf()
	lf.Game = &pkgmodel.LockedGame{Build: "x"}
	if err := StageWorkspace(t.TempDir(), lf); err == nil {
		t.Error("staged an invalid game")
	}
}

// errorChain is the messages of err and the errors it wraps.
func errorChain(err error) string {
	var b strings.Builder
	for err != nil {
		b.WriteString(err.Error() + "\n")
		u, ok := err.(interface{ Unwrap() error })
		if !ok {
			break
		}
		err = u.Unwrap()
	}
	return b.String()
}

func bdsPackage(t *testing.T, variant, entry string) pkgmodel.LockedPackage {
	p := samplePackage(t, pkgmodel.BDSID, "github.com/liteldev/BDS", commit40, variant, entry)
	p.Files = []string{"bedrock_server.exe"}
	return p
}

func TestPackageOfTheServerIsReadAsTheGame(t *testing.T) {
	const zipEntry = `{"side":"server","platform":"win-x64","assets":[{"type":"zip","urls":` +
		`["https://example.com/bin/bedrock-server-1.21.130.4.zip"]}]}`
	for _, c := range []struct {
		name     string
		pkg      func(t *testing.T) pkgmodel.LockedPackage
		recorded *pkgmodel.LockedGame
		want     pkgmodel.LockedGame
	}{
		{"build of the URL", func(t *testing.T) pkgmodel.LockedPackage { return bdsPackage(t, "", zipEntry) },
			nil, pkgmodel.LockedGame{Build: "1.21.130.4", BuildHint: "windows"}},
		{"version", func(t *testing.T) pkgmodel.LockedPackage { return bdsPackage(t, "linux", serverEntry) },
			nil, pkgmodel.LockedGame{Build: "1.0.0", BuildHint: "linux"}},
		{"recorded game", func(t *testing.T) pkgmodel.LockedPackage { return bdsPackage(t, "", zipEntry) },
			&pkgmodel.LockedGame{Build: "1.21.131.1"}, pkgmodel.LockedGame{Build: "1.21.131.1"}},
	} {
		t.Run(c.name, func(t *testing.T) {
			root := t.TempDir()
			lf := lockOf(gitPackage(t, "github.com/a/b"), c.pkg(t))
			lf.Game = c.recorded
			writeFile(t, pkgPath(root), string(MarshalWorkspace(lf)))
			got := mustLoad(t, root)
			if got.Game == nil || *got.Game != c.want {
				t.Fatalf("game %+v, want %+v", got.Game, c.want)
			}
			if len(got.Packages) != 1 || got.Packages[0].Ref != "github.com/a/b" {
				t.Fatalf("packages %+v", got.Packages)
			}
		})
	}

	// A version that is no build is not recorded as the game.
	m := manifest(t, pkgmodel.BDSID, "1.0.0-beta.1", "", serverEntry)
	beta := bdsPackage(t, "", serverEntry)
	beta.Manifest = m
	if got, err := ReadLegacyServer(lockOf(beta)); err != nil || got.Game != nil || len(got.Packages) != 0 {
		t.Fatalf("beta: %+v, %v", got, err)
	}

	root := t.TempDir()
	writeFile(t, filepath.Join(root, ".lip", "state.json"), string(MarshalWorkspace(lockOf(
		bdsPackage(t, "", serverEntry), bdsPackage(t, "linux", serverEntry)))))
	if _, _, err := LoadWorkspace(root); err == nil || !strings.Contains(errorChain(err), "a second package of") {
		t.Fatalf("two packages of the server: %v", err)
	}
}

func TestWorkspaceOfLinuxX64(t *testing.T) {
	const entries = `{"side":"server","platform":"win-x64","assets":[{"type":"zip","urls":` +
		`["https://example.com/bedrock-server-1.21.130.4.zip"]}]},{"side":"server","platform":"linux-x64",` +
		`"assets":[{"type":"zip","urls":["https://example.com/bin-linux/bedrock-server-1.21.130.2.zip"]}]}`
	root := t.TempDir()
	lf := &pkgmodel.LockFile{Format: 4, Side: "server", Platform: "linux-x64",
		Packages: []pkgmodel.LockedPackage{bdsPackage(t, "", entries)}}
	writeFile(t, pkgPath(root), string(MarshalWorkspace(lf)))
	got := mustLoad(t, root)
	if got.Platform != "win-x64" || len(got.Packages) != 0 || got.Game == nil ||
		*got.Game != (pkgmodel.LockedGame{Build: "1.21.130.2", BuildHint: "linux"}) {
		t.Fatalf("read %+v, game %+v", got, got.Game)
	}

	for name, p := range map[string]pkgmodel.LockedPackage{
		"another package":            gitPackage(t, "github.com/a/b"),
		"a server without linux-x64": bdsPackage(t, "", serverEntry),
	} {
		root := t.TempDir()
		lf := &pkgmodel.LockFile{Format: 4, Side: "server", Platform: "linux-x64",
			Packages: []pkgmodel.LockedPackage{p}}
		writeFile(t, pkgPath(root), string(MarshalWorkspace(lf)))
		if _, _, err := LoadWorkspace(root); err == nil || !strings.Contains(errorChain(err), `for "win-x64" only`) {
			t.Errorf("%s: %v", name, err)
		}
	}
}

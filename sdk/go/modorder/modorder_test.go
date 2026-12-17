package modorder

import (
	"context"
	"os"
	"path/filepath"
	"reflect"
	"testing"

	json "github.com/goccy/go-json"

	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
)

func lockedPackage(t *testing.T, id, deps, folder string) pkgmodel.LockedPackage {
	t.Helper()
	entry := `{"side":"client","platform":"win-x64"`
	if deps != "" {
		entry += `,"deps":{` + deps + `}`
	}
	entry += `}`
	v, err := doc.ParseJSON([]byte(`{"format":4,"id":"`+id+`","version":"1.0.0","variants":{"":[`+entry+`]}}`), "x")
	if err != nil {
		t.Fatal(err)
	}
	return pkgmodel.LockedPackage{Manifest: v.(*doc.Object), Explicit: true, Ref: id,
		Files: []string{"mods/" + folder + "/manifest.json", "mods/" + folder + "/x.dll"}}
}

func TestOrderDependenciesFirstTiesByName(t *testing.T) {
	packages := []pkgmodel.LockedPackage{
		lockedPackage(t, "github.com/a/Zeta", `"github.com/a/Core":"*"`, "Zeta"),
		lockedPackage(t, "github.com/a/Core", "", "Core"),
		lockedPackage(t, "github.com/a/Alpha", `"github.com/a/Zeta":"^1.0.0"`, "Alpha"),
	}
	got := order([]string{"Alpha", "Core", "Loose", "Zeta", "beta"}, packages, "client", "win-x64", nil)
	want := []string{"beta", "Core", "Loose", "Zeta", "Alpha"}
	if !reflect.DeepEqual(got, want) {
		t.Fatalf("order = %v, want %v", got, want)
	}
}

func TestOrderWithoutStateIsByName(t *testing.T) {
	got := order([]string{"b", "A", "c"}, nil, "", "", nil)
	if want := []string{"A", "b", "c"}; !reflect.DeepEqual(got, want) {
		t.Fatalf("order = %v, want %v", got, want)
	}
}

func TestWrite(t *testing.T) {
	ctx := context.Background()
	dir := t.TempDir()
	for _, m := range []string{"B", "A", ".hidden"} {
		if err := os.MkdirAll(filepath.Join(dir, "mods", m), 0o755); err != nil {
			t.Fatal(err)
		}
	}
	if err := Write(ctx, dir, nil); err != nil {
		t.Fatal(err)
	}
	data, err := os.ReadFile(filepath.Join(dir, "mods", orderFileName))
	if err != nil {
		t.Fatal(err)
	}
	var f orderFile
	if err := json.Unmarshal(data, &f); err != nil {
		t.Fatal(err)
	}
	if f.FormatVersion != 1 || !reflect.DeepEqual(f.Order, []string{"A", "B"}) {
		t.Fatalf("file = %+v", f)
	}
	if err := Write(ctx, dir, []string{"B"}); err != nil {
		t.Fatal(err)
	}
	if got, err := Load(ctx, dir); err != nil || !reflect.DeepEqual(got, []string{"B", "A"}) {
		t.Fatalf("Load = %v, %v", got, err)
	}
	empty := t.TempDir()
	if err := Write(ctx, empty, nil); err != nil {
		t.Fatal(err)
	}
	if _, err := os.Stat(filepath.Join(empty, "mods")); !os.IsNotExist(err) {
		t.Fatalf("mods dir created: %v", err)
	}
}

func TestContent(t *testing.T) {
	want := "{\n  \"format_version\": 1,\n  \"order\": [\n    \"A&B\",\n    \"<c>\"\n  ]\n}\n"
	if got := string(formatContent([]string{"A&B", "<c>"})); got != want {
		t.Fatalf("formatContent = %q, want %q", got, want)
	}
	if got := string(formatContent(nil)); got != "{\n  \"format_version\": 1,\n  \"order\": []\n}\n" {
		t.Fatalf("formatContent(nil) = %q", got)
	}
	if got := computeOrder([]string{"b", "A"}, nil, []string{"b"}); !reflect.DeepEqual(got, []string{"b", "A"}) {
		t.Fatalf("computeOrder = %v", got)
	}
}

package modorder

import (
	"os"
	"path/filepath"
	"reflect"
	"testing"

	json "github.com/goccy/go-json"

	"github.com/LiteLDev/lip/sdk/go/doc"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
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
	dir := t.TempDir()
	for _, m := range []string{"B", "A", ".hidden"} {
		if err := os.MkdirAll(filepath.Join(dir, "mods", m), 0o755); err != nil {
			t.Fatal(err)
		}
	}
	if err := Write(dir, nil); err != nil {
		t.Fatal(err)
	}
	data, err := os.ReadFile(filepath.Join(dir, "mods", FileName))
	if err != nil {
		t.Fatal(err)
	}
	var f File
	if err := json.Unmarshal(data, &f); err != nil {
		t.Fatal(err)
	}
	if f.FormatVersion != 1 || !reflect.DeepEqual(f.Order, []string{"A", "B"}) {
		t.Fatalf("file = %+v", f)
	}
	// A preferred order is kept where no dependency rules it out, and a
	// reader loads in the order written.
	if err := Write(dir, []string{"B"}); err != nil {
		t.Fatal(err)
	}
	if got, err := Load(dir); err != nil || !reflect.DeepEqual(got, []string{"B", "A"}) {
		t.Fatalf("Load = %v, %v", got, err)
	}
	// No mods directory: nothing written.
	empty := t.TempDir()
	if err := Write(empty, nil); err != nil {
		t.Fatal(err)
	}
	if _, err := os.Stat(filepath.Join(empty, "mods")); !os.IsNotExist(err) {
		t.Fatalf("mods dir created: %v", err)
	}
}

func TestContent(t *testing.T) {
	want := "{\n  \"format_version\": 1,\n  \"order\": [\n    \"A&B\",\n    \"<c>\"\n  ]\n}\n"
	if got := string(Content([]string{"A&B", "<c>"})); got != want {
		t.Fatalf("Content = %q, want %q", got, want)
	}
	if got := string(Content(nil)); got != "{\n  \"format_version\": 1,\n  \"order\": []\n}\n" {
		t.Fatalf("Content(nil) = %q", got)
	}
	if got := Order([]string{"b", "A"}, nil, []string{"b"}); !reflect.DeepEqual(got, []string{"b", "A"}) {
		t.Fatalf("Order = %v", got)
	}
}

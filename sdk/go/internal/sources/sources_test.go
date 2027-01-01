package sources

import (
	"archive/zip"
	"context"
	"os"
	"path/filepath"
	"reflect"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
)

func TestDirectoryAndZipSources(t *testing.T) {
	dir := t.TempDir()
	if err := os.WriteFile(filepath.Join(dir, "lip.toml"), []byte("format = 4\n"), 0o644); err != nil {
		t.Fatal(err)
	}
	if err := os.MkdirAll(filepath.Join(dir, "sub"), 0o755); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(filepath.Join(dir, "sub", "hello.txt"), []byte("hello"), 0o644); err != nil {
		t.Fatal(err)
	}

	ds, err := Directory(dir)
	if err != nil {
		t.Fatalf("Directory: %v", err)
	}
	defer ds.Close()
	if got := ds.Files(); !reflect.DeepEqual(got, []string{"lip.toml", "sub/hello.txt"}) {
		t.Fatalf("Directory.Files = %v", got)
	}
	b, err := ds.Open(context.Background(), "sub/hello.txt")
	if err != nil || string(b) != "hello" {
		t.Fatalf("Directory.Open = %q, %v", b, err)
	}
	if _, err := ds.Open(context.Background(), "missing"); liperr.CodeOf(err) != liperr.CodeNotFound {
		t.Fatalf("missing file code = %q", liperr.CodeOf(err))
	}

	zp := filepath.Join(t.TempDir(), "test.zip")
	f, err := os.Create(zp)
	if err != nil {
		t.Fatal(err)
	}
	zw := zip.NewWriter(f)
	w, _ := zw.Create("a.txt")
	_, _ = w.Write([]byte("zipdata"))
	_ = zw.Close()
	_ = f.Close()

	zs, err := Zip(zp)
	if err != nil {
		t.Fatalf("Zip: %v", err)
	}
	defer zs.Close()
	if got := zs.Files(); !reflect.DeepEqual(got, []string{"a.txt"}) {
		t.Fatalf("Zip.Files = %v", got)
	}
	zb, err := zs.Open(context.Background(), "a.txt")
	if err != nil || string(zb) != "zipdata" {
		t.Fatalf("Zip.Open = %q, %v", zb, err)
	}
}

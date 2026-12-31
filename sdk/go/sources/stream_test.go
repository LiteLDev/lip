package sources

import (
	"archive/zip"
	"io"
	"os"
	"path/filepath"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/host"
)

// REQ-SDK-003
func TestSourcesStream(t *testing.T) {
	dir := t.TempDir()
	if err := os.WriteFile(filepath.Join(dir, "f"), []byte("hello"), 0o644); err != nil {
		t.Fatal(err)
	}
	zp := filepath.Join(t.TempDir(), "a.zip")
	f, err := os.Create(zp)
	if err != nil {
		t.Fatal(err)
	}
	zw := zip.NewWriter(f)
	w, _ := zw.Create("f")
	w.Write([]byte("hello"))
	zw.Close()
	f.Close()
	d, err1 := Directory(dir)
	z, err2 := Zip(zp)
	if err1 != nil || err2 != nil {
		t.Fatal(err1, err2)
	}
	for _, s := range []ArchiveSource{d, z} {
		r, ok := s.(host.StreamArchiveReader)
		if !ok {
			t.Fatal("no StreamArchiveReader")
		}
		rc, err := r.OpenStream(t.Context(), "f")
		if err != nil {
			t.Fatal(err)
		}
		b, err := io.ReadAll(rc)
		rc.Close()
		if err != nil || string(b) != "hello" {
			t.Errorf("%q, %v", b, err)
		}
		if _, err := r.OpenStream(t.Context(), "none"); err == nil {
			t.Error("missing file opened")
		}
	}
}

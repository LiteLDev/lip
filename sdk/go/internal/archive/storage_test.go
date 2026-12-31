package archive

import (
	"errors"
	"fmt"
	"os"
	"path/filepath"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/fetch"
)

func testStorage(t *testing.T) (*Storage, string) {
	oldL, oldM := LargeArchive, MemoryBudget
	LargeArchive, MemoryBudget = 100, 1000
	t.Cleanup(func() { LargeArchive, MemoryBudget = oldL, oldM })
	dir := t.TempDir()
	s := NewStorage(fetch.NewHTTPCache(dir, nil).CreateTemp)
	t.Cleanup(s.Close)
	return s, dir
}

func manyEntries(n, size int) []zipEntrySpec {
	var out []zipEntrySpec
	for i := range n {
		out = append(out, file(fmt.Sprintf("f%d", i), strings.Repeat(fmt.Sprintf("%03d-", i), size/4)))
	}
	return out
}

func TestStorageSpillsAndCleansUp(t *testing.T) {
	s, dir := testStorage(t)
	entries := manyEntries(5, 1200<<10)
	path := filepath.Join(t.TempDir(), "a.zip")
	writeFile(t, path, makeZip(t, entries...))
	z, err := s.OpenLocalZip(path)
	if err != nil {
		t.Fatal(err)
	}
	if len(s.files) != 1 {
		t.Fatal("no snapshot")
	}
	writeFile(t, path, []byte("changed"))
	if err := z.Prefetch(t.Context(), z.Keys()); err != nil {
		t.Fatal(err)
	}
	if s.spill == nil {
		t.Fatal("nothing spilled")
	}
	for _, e := range entries {
		if readKey(t, z, e.name) != e.data {
			t.Fatalf("%s differs", e.name)
		}
	}
	spill := s.spill
	s.Close()
	if _, err := spill.Stat(); err == nil {
		t.Error("spill file still open")
	}
	if left, _ := os.ReadDir(dir); len(left) > 0 {
		t.Errorf("left %v", left)
	}
}

func TestStorageCachedZipSurvivesDeletion(t *testing.T) {
	s, _ := testStorage(t)
	for _, keep := range []bool{true, false} {
		path := filepath.Join(t.TempDir(), "http-x")
		writeFile(t, path, makeZip(t, manyEntries(3, 400)...))
		c, err := s.ReadCachedZip(path, "The file", keep)
		if err != nil {
			t.Fatal(err)
		}
		z, err := c.Source(path, "the download")
		if err != nil {
			t.Fatal(err)
		}
		if err := os.Remove(path); err != nil {
			t.Fatal(err)
		}
		if got := readKey(t, z, "f1"); !strings.HasPrefix(got, "001-") {
			t.Errorf("got %q", got)
		}
	}
}

func TestStorageEmbeddedZip(t *testing.T) {
	s, _ := testStorage(t)
	inner := makeZip(t, manyEntries(6, 2000)...)
	for _, outer := range [][]byte{storedZip(t, "in.zip", string(inner)), makeZip(t, file("in.zip", string(inner)))} {
		path := filepath.Join(t.TempDir(), "o.zip")
		writeFile(t, path, outer)
		o, err := s.OpenLocalZip(path)
		if err != nil {
			t.Fatal(err)
		}
		z, err := s.OpenEmbeddedZip(Defer(func() (Source, error) { return o, nil }), "in.zip")
		if err != nil {
			t.Fatal(err)
		}
		if got := readKey(t, z, "f5"); !strings.HasPrefix(got, "005-") {
			t.Errorf("got %q", got[:8])
		}
		var ue *UnavailableError
		if _, err := s.OpenEmbeddedZip(o, "none"); !errors.As(err, &ue) {
			t.Errorf("missing = %v", err)
		}
	}
}

func TestParallelPrefetchReportsFirstError(t *testing.T) {
	z := makeZip(t, manyEntries(20, 800)...)
	corruptData(t, z, "f7")
	corruptData(t, z, "f15")
	s, err := NewZipBytesSource(z, "the ZIP archive")
	if err != nil {
		t.Fatal(err)
	}
	if err := s.Prefetch(t.Context(), s.Keys()); err == nil || !strings.Contains(err.Error(), "'f7'") {
		t.Fatalf("err = %v", err)
	}
}

package install

import (
	"bytes"
	"context"
	"io"
	"io/fs"
	"os"
	"path/filepath"
	"strings"
	"sync"

	"golang.org/x/text/unicode/norm"

	"github.com/LiteLDev/lip/sdk/go/internal/archive"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/txn"
)

const (
	minBatch = 4
	maxBatch = 256
)

type batchedWrite struct {
	step         *WriteStep
	target, full string
}

func foldPath(p string) string { return strings.ToUpper(norm.NFC.String(p)) }

// batchOf is the run of plain, independent writes at the start of steps
// that can be written together; nil when there are too few. Any write that
// needs the checks or effects of the one-by-one path ends the run.
func (in *Installer) batchOf(plan *Plan, steps []Step, owners *FileOwners, names spellingCache) []batchedWrite {
	if len(steps) < minBatch {
		return nil
	}
	if _, ok := steps[minBatch-1].(*WriteStep); !ok {
		return nil
	}
	var out []batchedWrite
	files := map[string]bool{}
	dirs := map[string]string{} // folded -> as spelled
	plain := map[string]bool{}  // directories checked for links
	var plainDir func(dir string) bool
	plainDir = func(dir string) bool {
		if dir == plan.Root || !isInside(plan.Root, dir) {
			return true
		}
		if ok, seen := plain[dir]; seen {
			return ok
		}
		ok := plainDir(filepath.Dir(dir))
		if ok {
			info, err := os.Lstat(dir)
			switch {
			case err == nil:
				ok = info.IsDir() && info.Mode()&(fs.ModeSymlink|fs.ModeIrregular) == 0
			case !os.IsNotExist(err):
				ok = false
			}
		}
		plain[dir] = ok
		return ok
	}
	for _, step := range steps[:min(len(steps), maxBatch)] {
		s, ok := step.(*WriteStep)
		if !ok || s.Reader != nil || isAbsoluteSlash(s.Target) || !isSafeRelativePath(s.Target) ||
			strings.Contains(s.Target, "~") || strings.Contains(strings.ToLower(s.Target), ".bak") {
			break
		}
		if s.Source != nil && !archive.Concurrent(s.Source, s.Key) {
			break
		}
		target, ok := in.resolveName(plan.Root, s.Target, names)
		if !ok || IsMetaPath(target) {
			break
		}
		if _, owned := owners.OwnerOf(target); owned {
			break
		}
		full := fullPath(plan.Root, target)
		key := foldPath(target)
		if files[key] || dirs[key] != "" {
			break
		}
		fits := true
		for i := strings.IndexByte(key, '/'); i >= 0 && fits; {
			d := key[:i]
			spelled := target[:min(i, len(target))]
			if prev := dirs[d]; files[d] || (prev != "" && prev != spelled) {
				fits = false
			}
			j := strings.IndexByte(key[i+1:], '/')
			if j < 0 {
				break
			}
			i += 1 + j
		}
		if !fits || !plainDir(filepath.Dir(full)) {
			break
		}
		if info, err := os.Lstat(full); err == nil {
			if !info.Mode().IsRegular() || s.SkipIfExists || matchesAny(s.Preserve, target) {
				break
			}
		} else if !os.IsNotExist(err) {
			break
		}
		files[key] = true
		for i := range len(key) {
			if key[i] == '/' {
				dirs[key[:i]] = target[:min(i, len(target))]
			}
		}
		out = append(out, batchedWrite{s, target, full})
	}
	if len(out) < minBatch {
		return nil
	}
	return out
}

func writeBatch(ctx context.Context, tx *txn.Transaction, batch []batchedWrite, count func(int64)) (int, error) {
	if count != nil {
		var mu sync.Mutex
		add := count
		count = func(n int64) {
			mu.Lock()
			defer mu.Unlock()
			add(n)
		}
	}
	writes := make([]txn.FileWrite, len(batch))
	for i, b := range batch {
		writes[i] = txn.FileWrite{Path: b.full, Open: func() (io.ReadCloser, error) {
			var r io.ReadCloser = io.NopCloser(bytes.NewReader(b.step.Bytes))
			if b.step.Source != nil {
				var err error
				if r, err = b.step.Source.Open(b.step.Key); err != nil {
					return nil, err
				}
			}
			return struct {
				io.Reader
				io.Closer
			}{&countingReader{ctx: ctx, r: r, add: count}, r}, nil
		}}
	}
	return tx.WriteFiles(writes)
}

// PlacedKeys are the files of src that the placements of a "self" or "zip"
// asset write; nil for other assets or when a placement fails.
func PlacedKeys(asset pkgmodel.Asset, src archive.Source) []string {
	if asset.Type != pkgmodel.AssetSelf && asset.Type != pkgmodel.AssetZip {
		return nil
	}
	keys, err := archive.ListKeys(src)
	if err != nil {
		return nil
	}
	skip := ""
	if asset.Type == pkgmodel.AssetSelf {
		skip = archive.ToothFileName
		for _, k := range keys {
			if k == archive.PackageFileName {
				skip = k
				break
			}
		}
	}
	files := make([]assetFile, 0, len(keys))
	for _, k := range keys {
		if k != skip || skip == "" {
			files = append(files, assetFile{path: k})
		}
	}
	var out []string
	seen := map[string]bool{}
	for _, p := range asset.Place {
		if err := planPlacement("", 0, p, files, func(_, key string) error {
			if !seen[key] {
				seen[key] = true
				out = append(out, key)
			}
			return nil
		}); err != nil {
			return nil
		}
	}
	return out
}

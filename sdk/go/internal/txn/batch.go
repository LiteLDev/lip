package txn

import (
	"fmt"
	"io"
	"path/filepath"
	"runtime"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/internal/par"
)

// FileWrite is one file of WriteFiles: Open gives its content.
type FileWrite struct {
	Path string
	Open func() (io.ReadCloser, error)
}

// WriteFiles writes independent files as WriteFile does one after another:
// it records all of them in the journal at once, then writes them in
// parallel. The paths must not overlap. On failure it returns the index of
// the first file that failed; every write has ended when it returns.
func (t *Transaction) WriteFiles(files []FileWrite) (int, error) {
	if len(files) == 0 {
		return -1, nil
	}
	if err := t.Begin(); err != nil {
		return 0, err
	}
	type job struct {
		path, backup string
	}
	jobs := make([]job, len(files))
	var entries []entry
	created := map[string]bool{}
	known := map[string]bool{}
	var taken []string
	defer func() {
		for _, k := range taken {
			delete(t.reserved, k)
		}
	}()
	for i, f := range files {
		path := t.abs(f.Path)
		jobs[i].path = path
		var missing []string
		for d := filepath.Dir(path); !known[d]; {
			known[d] = true
			if dirExists(t.fs, d) {
				break
			}
			created[d] = true
			missing = append(missing, d)
			parent := filepath.Dir(d)
			if parent == d {
				break
			}
			d = parent
		}
		for k := len(missing) - 1; k >= 0; k-- {
			entries = append(entries, entry{op: opCreateDirectory, path: missing[k]})
		}
		if !created[filepath.Dir(path)] && fileExists(t.fs, path) {
			backup := t.backupPath(path)
			wasHidden := false
			if runtime.GOOS == "windows" {
				var err error
				if wasHidden, err = t.fs.Hidden(path); err != nil {
					return i, err
				}
			}
			t.reserved[pathKey(backup)] = struct{}{}
			taken = append(taken, pathKey(backup))
			jobs[i].backup = backup
			entries = append(entries, entry{op: opBackup, path: path, to: backup, hasTo: true, hidden: wasHidden})
		}
		entries = append(entries, entry{op: opCreateFile, path: path})
	}
	var b strings.Builder
	for _, e := range entries {
		b.WriteString(serialize(toJournal(t.root, e)))
		b.WriteByte('\n')
	}
	if _, err := io.WriteString(t.journal, b.String()); err != nil {
		return 0, wrap(err, fmt.Sprintf("Cannot write to the journal '%s', where the package manager records its"+
			" changes so that they can be undone.", show(t.root, t.journalPath)))
	}
	t.entries = append(t.entries, entries...)

	for _, e := range entries {
		if e.op == opCreateDirectory {
			if err := t.fs.MkdirAll(e.path); err != nil {
				for i, j := range jobs {
					if strings.HasPrefix(j.path, e.path+string(filepath.Separator)) {
						return i, err
					}
				}
				return 0, err
			}
		}
	}
	errs := make([]error, len(files))
	limit := par.Workers()
	if t.opts.Progress != nil {
		limit = 1
	}
	err := par.ForEach(len(files), limit, func(i int) (err error) {
		defer func() { errs[i] = err }()
		j := jobs[i]
		r, err := files[i].Open()
		if err != nil {
			return err
		}
		defer r.Close()
		if j.backup != "" {
			if err := t.fs.Rename(j.path, j.backup); err != nil {
				return err
			}
			if err := setHiddenWrapped(t.fs, j.backup, true); err != nil {
				return err
			}
		}
		out, err := t.fs.Create(j.path)
		if err != nil {
			return err
		}
		if err := t.copy(out, r); err != nil {
			out.Close()
			return err
		}
		return out.Close()
	})
	if err == nil {
		return -1, nil
	}
	for i, e := range errs {
		if e != nil {
			return i, e
		}
	}
	return 0, err
}

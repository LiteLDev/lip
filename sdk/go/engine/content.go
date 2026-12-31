package engine

import (
	"archive/zip"
	"bufio"
	"bytes"
	"compress/flate"
	"context"
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"os"
	"path/filepath"
	"slices"
	"sort"
	"strings"
	"time"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/archive"
	"github.com/LiteLDev/lip/sdk/go/internal/compat"
	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/hostenv"
	"github.com/LiteLDev/lip/sdk/go/internal/hoststream"
	"github.com/LiteLDev/lip/sdk/go/internal/install"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
	"github.com/LiteLDev/lip/sdk/go/internal/txn"
)

// fixedArchiveTime gives deterministic ZIP archives in .lip/local/<sha256>.
var fixedArchiveTime = time.Date(2000, 1, 1, 0, 0, 0, 0, time.UTC)

// LocalPackage is a content package read from a local path by Engine.ReadLocal
// (protocol/lip-sdk.3.scd, "engine").
type LocalPackage struct {
	ID       string `json:"id"`
	Version  string `json:"version"`
	Name     string `json:"name"`
	Type     string `json:"type"`
	Manifest []byte `json:"manifest"`

	archive host.ArchiveReader
}

// ReadLocal reads a local path as a content package through
// Host.SourceProvider.ReadLocal (protocol/lip-sdk.3.scd, "engine").
func (e *Engine) ReadLocal(ctx context.Context, path string) (*LocalPackage, error) {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return nil, &lip.Error{Code: lip.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	if path == "" {
		return nil, &lip.Error{Code: lip.CodeLocalNotFound, Message: "local path is empty"}
	}
	abs, err := filepath.Abs(path)
	if err != nil {
		return nil, &lip.Error{Code: lip.CodeLocalNotFound, Message: err.Error(), Err: err}
	}
	if _, err := os.Stat(abs); err != nil {
		if os.IsNotExist(err) {
			return nil, &lip.Error{Code: lip.CodeLocalNotFound, Message: fmt.Sprintf("'%s' does not exist.", path), Err: err}
		}
		return nil, toLipError(err)
	}
	if e.opts.SourceProvider == nil {
		return nil, &lip.Error{
			Code:    lip.CodeLocalNotAPackage,
			Message: fmt.Sprintf("'%s' is not a package and no host SourceProvider is configured.", path),
		}
	}
	platform, err := e.platform()
	if err != nil {
		return nil, toLipError(err)
	}
	provided, err := e.opts.SourceProvider.ReadLocal(ctx, abs, e.side, platform)
	if err != nil {
		if ctx != nil && ctx.Err() != nil {
			return nil, &lip.Error{Code: lip.CodeTaskCancelled, Message: ctx.Err().Error(), Err: ctx.Err()}
		}
		return nil, err
	}
	if provided == nil {
		return nil, &lip.Error{
			Code:    lip.CodeLocalNotAPackage,
			Message: fmt.Sprintf("'%s' is not a recognized local content package.", path),
		}
	}
	parsed, err := pkgfile.ParseTOML(provided.Manifest)
	if err != nil {
		var te *doc.TOMLError
		if errors.As(err, &te) {
			return nil, &lip.Error{Code: lip.CodeTOMLParse, Message: err.Error(), Err: err}
		}
		return nil, &lip.Error{Code: lip.CodeInvalidPackage, Message: err.Error(), Err: err}
	}
	name := ""
	if provided.Name != nil && *provided.Name != "" {
		name = *provided.Name
	} else if parsed.Info != nil && parsed.Info.Name != "" {
		name = parsed.Info.Name
	} else {
		base := filepath.Base(abs)
		name = strings.TrimSuffix(base, filepath.Ext(base))
	}
	contentType := ""
	if provided.ContentType != nil && *provided.ContentType != "" {
		contentType = *provided.ContentType
	} else if entry := parsed.SelectEntry("", e.side, platform); entry != nil && len(entry.Assets) > 0 {
		contentType = string(entry.Assets[0].Type)
	}
	return &LocalPackage{
		ID:       parsed.ID,
		Version:  parsed.Version,
		Name:     name,
		Type:     contentType,
		Manifest: bytes.Clone(provided.Manifest),
		archive:  provided.Archive,
	}, nil
}

// Store keeps a content package archive at <workspace>/.lip/local/<sha256> and
// returns its absolute path (protocol/lip-sdk.3.scd, "Local content").
func (e *Engine) Store(ctx context.Context, pkg *LocalPackage) (string, error) {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return "", &lip.Error{Code: lip.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	if pkg == nil || len(pkg.Manifest) == 0 {
		return "", &lip.Error{Code: lip.CodeInvalidArgument, Message: "The package to store was not read by ReadLocal."}
	}
	path, err := storeLocalZip(ctx, e.dir, pkg.Manifest, pkg.archive)
	if err != nil {
		return "", toLipError(&engineError{Msg: fmt.Sprintf("Cannot keep the archive of %s in the workspace.", pkg.ID), Err: err})
	}
	return path, nil
}

// storeLocalZip writes a deterministic ZIP archive containing manifest (as
// "lip.toml") and any files from reader into <root>/.lip/local/<sha256> and
// returns its absolute path.
func storeLocalZip(ctx context.Context, root string, manifest []byte, reader host.ArchiveReader) (string, error) {
	return storeZipAtomically(root, func(w io.Writer) error {
		zw := zip.NewWriter(w)
		f, err := zw.CreateHeader(&zip.FileHeader{
			Name:     pkgmodel.PackageFileName,
			Method:   zip.Deflate,
			Modified: fixedArchiveTime,
		})
		if err != nil {
			return err
		}
		if _, err := f.Write(manifest); err != nil {
			return err
		}
		if reader != nil {
			files := slices.Clone(reader.Files())
			sort.Strings(files)
			for _, name := range files {
				if name == pkgmodel.PackageFileName {
					continue
				}
				if ctx != nil {
					if err := ctx.Err(); err != nil {
						return err
					}
				}
				if err := storeEntry(ctx, zw, reader, name); err != nil {
					return err
				}
			}
		}
		return zw.Close()
	})
}

// storeEntry copies one file of reader into zw.
func storeEntry(ctx context.Context, zw *zip.Writer, reader host.ArchiveReader, name string) error {
	rc, err := hoststream.Open(ctx, reader, name)
	if err != nil {
		return err
	}
	defer rc.Close()
	in := bufio.NewReaderSize(rc, 64<<10)
	head, err := in.Peek(4)
	if err != nil && err != io.EOF {
		return err
	}
	method := zip.Deflate
	if isZipBytes(head) {
		method = zip.Store
	}
	entry, err := zw.CreateHeader(&zip.FileHeader{
		Name:     name,
		Method:   method,
		Modified: fixedArchiveTime,
	})
	if err != nil {
		return err
	}
	_, err = io.Copy(entry, in)
	return err
}

func isZipBytes(b []byte) bool {
	return len(b) >= 4 && b[0] == 'P' && b[1] == 'K' && (b[2] == 3 || b[2] == 5 || b[2] == 7)
}

func storeAdoptedZip(root string, item host.AdoptedContent) (string, error) {
	return storeZipAtomically(root, func(w io.Writer) error {
		zw := zip.NewWriter(w)
		f, err := zw.CreateHeader(&zip.FileHeader{
			Name:     pkgmodel.PackageFileName,
			Method:   zip.Deflate,
			Modified: fixedArchiveTime,
		})
		if err != nil {
			return err
		}
		if _, err := f.Write(item.Manifest); err != nil {
			return err
		}
		if item.ContentPath != "" && item.ContentFileName != "" {
			info, err := os.Stat(item.ContentPath)
			if err != nil {
				return err
			}
			inner, err := zw.CreateHeader(&zip.FileHeader{
				Name:     item.ContentFileName,
				Method:   zip.Store,
				Modified: fixedArchiveTime,
			})
			if err != nil {
				return err
			}
			if info.IsDir() {
				src, err := archive.NewDirectorySource(item.ContentPath)
				if err != nil {
					return err
				}
				if err := writeSourceAsZip(src, inner); err != nil {
					return err
				}
			} else {
				in, err := os.Open(item.ContentPath)
				if err != nil {
					return err
				}
				_, copyErr := io.Copy(inner, in)
				in.Close()
				if copyErr != nil {
					return copyErr
				}
			}
		}
		return zw.Close()
	})
}

// writeSourceAsZip writes the files of src as a ZIP, compressed with the
// fastest deflate level.
func writeSourceAsZip(src archive.Source, out io.Writer) error {
	keys, err := archive.ListKeys(src)
	if err != nil {
		return err
	}
	keys = slices.Clone(keys)
	sort.Strings(keys)
	zw := zip.NewWriter(out)
	// A zip.Writer compresses one file at a time, so one compressor serves all.
	var compressor *flate.Writer
	zw.RegisterCompressor(zip.Deflate, func(w io.Writer) (io.WriteCloser, error) {
		if compressor == nil {
			c, err := flate.NewWriter(w, flate.BestSpeed)
			if err != nil {
				return nil, err
			}
			compressor = c
		} else {
			compressor.Reset(w)
		}
		return compressor, nil
	})
	for _, k := range keys {
		w, err := zw.CreateHeader(&zip.FileHeader{Name: k, Method: zip.Deflate, Modified: fixedArchiveTime})
		if err != nil {
			return err
		}
		r, err := src.Open(k)
		if err != nil {
			return err
		}
		_, copyErr := io.Copy(w, r)
		r.Close()
		if copyErr != nil {
			return copyErr
		}
	}
	return zw.Close()
}

func storeZipAtomically(root string, writeFn func(io.Writer) error) (string, error) {
	abs, err := filepath.Abs(root)
	if err != nil {
		return "", err
	}
	if err := txn.EnsureMetaDir(abs); err != nil {
		return "", err
	}
	dir := filepath.Join(abs, filepath.FromSlash(pkgfile.LocalDir))
	if err := os.MkdirAll(dir, 0o755); err != nil {
		return "", err
	}
	tmp, err := os.CreateTemp(dir, ".content-*.tmp")
	if err != nil {
		return "", err
	}
	defer os.Remove(tmp.Name())
	hash := sha256.New()
	if err := writeFn(io.MultiWriter(tmp, hash)); err != nil {
		tmp.Close()
		return "", err
	}
	if err := tmp.Close(); err != nil {
		return "", err
	}
	target := filepath.Join(dir, hex.EncodeToString(hash.Sum(nil)))
	if info, err := os.Stat(target); err == nil && info.Mode().IsRegular() {
		return target, nil
	}
	if err := os.Rename(tmp.Name(), target); err != nil {
		return "", err
	}
	return target, nil
}

// Adopt delegates unowned content discovery to Host.AssetHandler.ScanUnowned
// and records adopted packages in state.json (protocol/lip-workspace.7.scd,
// "Adoption").
func (e *Engine) Adopt(ctx context.Context) ([]string, error) {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return nil, &lip.Error{Code: lip.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	if e.opts.AssetHandler == nil {
		return []string{}, nil
	}
	info, err := os.Stat(e.dir)
	if err != nil || !info.IsDir() {
		return []string{}, nil
	}
	if !e.opts.Concurrent && txn.HasJournal(e.dir) {
		return []string{}, nil
	}
	if err := txn.EnsureMetaDir(e.dir); err != nil {
		return nil, toLipError(err)
	}
	release, err := e.lock(ctx)
	if err != nil {
		return nil, toLipError(err)
	}
	defer release()

	if txn.HasJournal(e.dir) {
		return []string{}, nil
	}
	lf, exists, err := pkgfile.LoadWorkspace(e.dir)
	if err != nil {
		return nil, toLipError(err)
	}
	if !exists {
		if _, ok := compat.ReadToothLock(e.dir); ok {
			return []string{}, nil
		}
		platform, err := e.platform()
		if err != nil {
			return nil, toLipError(err)
		}
		lf = &pkgmodel.LockFile{Format: pkgmodel.Format, Side: e.side, Platform: platform}
	} else if lf.Side != e.side {
		return []string{}, nil
	}

	installedStates := make([]host.PackageAssetState, 0, len(lf.Packages))
	installedIDs := map[string]bool{}
	for i := range lf.Packages {
		p := &lf.Packages[i]
		installedIDs[ref.Fold(stringMember(p.Manifest, "id"))] = true
		files := slices.Clone(p.Files)
		if files == nil {
			files = []string{}
		}
		installedStates = append(installedStates, host.PackageAssetState{
			Identity:   install.LockedIdentity(p),
			Files:      files,
			AssetTypes: lockedAssetTypes(p, lf.Side, lf.Platform),
			AssetData:  cloneAssetDataMap(p.AssetData),
		})
	}

	items, err := e.opts.AssetHandler.ScanUnowned(ctx, host.UnownedScanRequest{
		Workspace: e.dir,
		Side:      lf.Side,
		Platform:  lf.Platform,
		Installed: installedStates,
	})
	if err != nil {
		if ctx != nil && ctx.Err() != nil {
			return nil, &lip.Error{Code: lip.CodeTaskCancelled, Message: ctx.Err().Error(), Err: ctx.Err()}
		}
		return nil, err
	}
	if len(items) == 0 {
		return []string{}, nil
	}

	adopted := []string{}
	for _, item := range items {
		if ctx != nil {
			if err := ctx.Err(); err != nil {
				return nil, &lip.Error{Code: lip.CodeTaskCancelled, Message: err.Error(), Err: err}
			}
		}
		if item.ID == "" || installedIDs[ref.Fold(item.ID)] {
			continue
		}
		parsed, err := pkgfile.ParseTOML(item.Manifest)
		if err != nil {
			e.info(fmt.Sprintf("Not adopting %s: %v", item.Label, err))
			continue
		}
		archivePath, err := storeAdoptedZip(e.dir, item)
		if err != nil {
			e.info(fmt.Sprintf("Not adopting %s: cannot store its archive: %v", item.Label, err))
			continue
		}
		source, err := ref.FromFile(archivePath, "")
		if err != nil {
			e.info(fmt.Sprintf("Not adopting %s: %v", item.Label, err))
			continue
		}
		files := slices.Clone(item.Files)
		if files == nil {
			files = []string{}
		}
		installedIDs[ref.Fold(item.ID)] = true
		lf.Packages = append(lf.Packages, pkgmodel.LockedPackage{
			Manifest:  parsed.Raw,
			Explicit:  true,
			Ref:       source.String(),
			Files:     files,
			AssetData: cloneAssetDataMap(item.AssetData),
		})
		adopted = append(adopted, item.ID)
		e.info(fmt.Sprintf("Adopted %s as %s %s.", item.Label, pkgmodel.DisplayID(item.ID), item.Version))
	}
	if len(adopted) == 0 {
		e.pruneLocal(lf)
		return []string{}, nil
	}
	if err := pkgfile.ValidateWorkspace(lf); err != nil {
		return nil, toLipError(err)
	}
	if err := pkgfile.SaveWorkspace(e.dir, lf); err != nil {
		return nil, toLipError(err)
	}
	e.pruneLocal(lf)
	return adopted, nil
}

func lockedAssetTypes(p *pkgmodel.LockedPackage, side, platform string) []string {
	out := []string{}
	parsed, err := pkgfile.Parse(p.Manifest)
	if err != nil {
		return out
	}
	entry := parsed.SelectEntry(p.Variant, side, platform)
	if entry == nil {
		return out
	}
	for _, a := range entry.Assets {
		t := string(a.Type)
		if !slices.Contains(out, t) {
			out = append(out, t)
		}
	}
	return out
}

func cloneAssetDataMap(in map[string]json.RawMessage) map[string]json.RawMessage {
	if len(in) == 0 {
		return nil
	}
	out := make(map[string]json.RawMessage, len(in))
	for k, v := range in {
		out[k] = append(json.RawMessage(nil), v...)
	}
	return out
}

func (e *Engine) platform() (string, error) {
	if e.opts.Platform != "" {
		return e.opts.Platform, nil
	}
	lf, ok, err := pkgfile.LoadWorkspace(e.dir)
	if err != nil {
		return "", err
	}
	if ok {
		return lf.Platform, nil
	}
	return hostenv.Platform(e.env), nil
}

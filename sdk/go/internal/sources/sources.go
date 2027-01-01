// Package sources opens directory archives and ZIP archives
// (protocol/lip-package.7.scd, "Terms").
package sources

import (
	"context"
	"errors"
	"io"
	"io/fs"

	"github.com/LiteLDev/lip/sdk/go/internal/archive"
	"github.com/LiteLDev/lip/sdk/go/internal/host"
	"github.com/LiteLDev/lip/sdk/go/internal/hoststream"
	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
)

type archiveAdapter struct {
	src archive.Source
}

func (a *archiveAdapter) Files() []string {
	keys := a.src.Keys()
	out := make([]string, len(keys))
	copy(out, keys)
	return out
}

func (a *archiveAdapter) Open(ctx context.Context, file string) ([]byte, error) {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return nil, &liperr.Error{Code: liperr.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	rc, err := a.src.Open(file)
	if err != nil {
		return nil, wrapArchiveError(err)
	}
	defer rc.Close()
	data, err := io.ReadAll(rc)
	if err != nil {
		if ctx != nil && ctx.Err() != nil {
			return nil, &liperr.Error{Code: liperr.CodeTaskCancelled, Message: ctx.Err().Error(), Err: ctx.Err()}
		}
		return nil, wrapArchiveError(err)
	}
	return data, nil
}

// OpenStream implements host.StreamArchiveReader.
func (a *archiveAdapter) OpenStream(ctx context.Context, file string) (io.ReadCloser, error) {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return nil, &liperr.Error{Code: liperr.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	rc, err := a.src.Open(file)
	if err != nil {
		return nil, wrapArchiveError(err)
	}
	return hoststream.Stream(ctx, rc, wrapArchiveError), nil
}

func (a *archiveAdapter) Close() error { return nil }

func wrapArchiveError(err error) error {
	if err == nil {
		return nil
	}
	if errors.Is(err, context.Canceled) || errors.Is(err, context.DeadlineExceeded) {
		return &liperr.Error{Code: liperr.CodeTaskCancelled, Message: err.Error(), Err: err}
	}
	if errors.Is(err, fs.ErrNotExist) {
		return &liperr.Error{Code: liperr.CodeLocalNotFound, Message: err.Error(), Err: err}
	}
	var damaged *archive.DamagedError
	var notPkg *archive.NotPackageError
	if errors.As(err, &damaged) || errors.As(err, &notPkg) {
		return &liperr.Error{Code: liperr.CodeInvalidPackage, Message: err.Error(), Err: err}
	}
	if errors.Is(err, archive.ErrNoFile) {
		return &liperr.Error{Code: liperr.CodeNotFound, Message: err.Error(), Err: err}
	}
	return &liperr.Error{Code: liperr.CodeOperationFailed, Message: err.Error(), Err: err}
}

// Directory opens a directory archive at path.
func Directory(path string) (host.StreamArchiveReader, error) {
	src, err := archive.NewDirectorySource(path)
	if err != nil {
		return nil, wrapArchiveError(err)
	}
	return &archiveAdapter{src: src}, nil
}

// Zip opens a ZIP archive at path.
func Zip(path string) (host.StreamArchiveReader, error) {
	src, err := archive.NewZipFileSource(path, path)
	if err != nil {
		return nil, wrapArchiveError(err)
	}
	return &archiveAdapter{src: src}, nil
}

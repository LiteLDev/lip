package engine

import (
	"context"
	"errors"
	"fmt"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/internal/hostenv"
	"github.com/LiteLDev/lip/sdk/go/internal/localcontent"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
)

// LocalPackage is a content package read from a local path by ReadLocal
// (prot/lip-sdk.3.scd, "engine").
type LocalPackage struct {
	ID       string `json:"id"`
	Version  string `json:"version"`
	Name     string `json:"name"`
	Type     string `json:"type"`
	Manifest []byte `json:"manifest"`

	pkg *localcontent.Package
}

// ReadLocal reads a local path as a content package for side and platform
// (prot/lip-package.7.scd, "Content packages", "Local paths").
func ReadLocal(ctx context.Context, path, side, platform string) (*LocalPackage, error) {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return nil, &lip.Error{Code: lip.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	p, err := localcontent.ReadPath(path, side, platform)
	if err != nil {
		return nil, toLipError(&engineError{Msg: fmt.Sprintf("Cannot read '%s' as a mod, a pack, an add-on or a world.", path), Err: err})
	}
	return &LocalPackage{ID: p.ID, Version: p.Version, Name: p.Name, Type: string(p.Type), Manifest: p.Manifest, pkg: p}, nil
}

// Store keeps a content package archive at <workspace>/.lip/local/<sha256> and
// returns its absolute path (prot/lip-sdk.3.scd, "Local content").
func (e *Engine) Store(ctx context.Context, pkg *LocalPackage) (string, error) {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return "", &lip.Error{Code: lip.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	if pkg == nil || pkg.pkg == nil {
		return "", &lip.Error{Code: lip.CodeInvalidArgument, Message: "The package to store was not read by ReadLocal."}
	}
	path, err := pkg.pkg.Store(e.dir)
	if err != nil {
		return "", toLipError(&engineError{Msg: fmt.Sprintf("Cannot keep the archive of %s in the workspace.", pkg.ID), Err: err})
	}
	return path, nil
}

// ImportLocalMod installs the content package of a local mod at path and
// returns its identity (prot/lip-workspace.7.scd, "Content packages").
func (e *Engine) ImportLocalMod(ctx context.Context, path string) (string, error) {
	platform, err := e.platform()
	if err != nil {
		return "", toLipError(err)
	}
	p, err := ReadLocal(ctx, path, e.side, platform)
	if err != nil {
		return "", err
	}
	if p.Type != string(pkgmodel.AssetMcmod) {
		return "", &lip.Error{
			Code:    lip.CodeInvalidArgument,
			Message: fmt.Sprintf("'%s' is no mod: it is content of the type \"%s\".", path, p.Type),
		}
	}
	stored, err := e.Store(ctx, p)
	if err != nil {
		return "", err
	}
	err = e.Install(ctx, []string{stored}, OperationOptions{})
	if errors.Is(err, errAlreadyExplicitlyInstalled) || lip.CodeOf(err) == lip.CodeAlreadyInstalled {
		err = e.Update(ctx, []string{stored}, OperationOptions{})
	}
	if err != nil {
		return "", err
	}
	return p.ID, nil
}

// ReleaseLocalMod uninstalls the content package of a local mod by identity.
func (e *Engine) ReleaseLocalMod(ctx context.Context, identity string) error {
	return e.Uninstall(ctx, []string{identity}, OperationOptions{})
}

// Adopt adopts unowned content in the workspace and returns the adopted
// identities (prot/lip-workspace.7.scd, "Adoption").
func (e *Engine) Adopt(ctx context.Context) ([]string, error) {
	if ctx != nil {
		if err := ctx.Err(); err != nil {
			return nil, &lip.Error{Code: lip.CodeTaskCancelled, Message: err.Error(), Err: err}
		}
	}
	if e.side != pkgmodel.SideClient {
		return []string{}, nil
	}
	platform, err := e.platform()
	if err != nil {
		return nil, toLipError(err)
	}
	ids, err := localcontent.Adopt(e.dir, e.inst.Layout, platform, e.info)
	if err != nil {
		return nil, toLipError(err)
	}
	if ids == nil {
		ids = []string{}
	}
	return ids, nil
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

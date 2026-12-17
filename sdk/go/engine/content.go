package engine

import (
	"context"
	"errors"
	"fmt"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/localcontent"
	"github.com/LiteLDev/lip/sdk/go/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
)

// Content packages (prot/lip-package.7.scd, "Content packages"; prot/lip-
// workspace.7.scd, "Content packages", "Adoption"): reading the content at a
// local path, keeping its archive in .lip/local, installing a local mod and
// adopting content that no package owns.

// LocalPackage is the content package of the content at a local path
// (ReadLocal): its id, version, name (info.name), type ("mcmod", "mcpack",
// "mcaddon" or "mcworld") and package file (lip.toml).
type LocalPackage struct {
	ID       string `json:"id"`
	Version  string `json:"version"`
	Name     string `json:"name"`
	Type     string `json:"type"`
	Manifest []byte `json:"manifest"`

	pkg *localcontent.Package
}

// ReadLocal reads the content at the local path path, a file or a directory,
// as prot/lip-package.7.scd, "Local paths" reads it, and makes its content
// package with an entry for side and platform. A path that names a LeviMC
// package, or no content, fails.
func ReadLocal(ctx context.Context, path, side, platform string) (*LocalPackage, error) {
	if err := ctx.Err(); err != nil {
		return nil, err
	}
	p, err := localcontent.ReadPath(path, side, platform)
	if err != nil {
		return nil, &Error{Msg: fmt.Sprintf("Cannot read '%s' as a mod, a pack, an add-on or a world.", path), Err: err}
	}
	return &LocalPackage{ID: p.ID, Version: p.Version, Name: p.Name, Type: string(p.Type), Manifest: p.Manifest,
		pkg: p}, nil
}

// Store writes the archive of a content package to the workspace, at
// .lip/local/<sha256 of the archive> (prot/lip-workspace.7.scd, "Content
// packages"), unless it is there, and returns its absolute path: the package
// argument that installs it.
func (e *Engine) Store(ctx context.Context, p *LocalPackage) (string, error) {
	if err := ctx.Err(); err != nil {
		return "", err
	}
	if p == nil || p.pkg == nil {
		return "", &Error{Msg: "The package to store was not read by ReadLocal."}
	}
	path, err := p.pkg.Store(e.Dir)
	if err != nil {
		return "", &Error{Msg: fmt.Sprintf("Cannot keep the archive of %s in the workspace.", p.ID), Err: err}
	}
	return path, nil
}

// ImportLocalMod installs the content package of the local mod at path,
// explicitly, by the package argument of its archive in .lip/local (Store),
// and returns its identity. When that package is explicitly installed
// already, the package read replaces it when it differs in version, as
// updating does. Content that is no mod fails.
func (e *Engine) ImportLocalMod(ctx context.Context, path string) (string, error) {
	platform, err := e.platform()
	if err != nil {
		return "", err
	}
	p, err := ReadLocal(ctx, path, e.side, platform)
	if err != nil {
		return "", err
	}
	if p.Type != string(pkgmodel.AssetMcmod) {
		return "", &Error{Msg: fmt.Sprintf("'%s' is no mod: it is content of the type \"%s\".", path, p.Type),
			Code: lip.CodeInvalidArgument}
	}
	stored, err := e.Store(ctx, p)
	if err != nil {
		return "", err
	}
	err = e.Install(ctx, []string{stored}, OperationOptions{})
	if errors.Is(err, ErrAlreadyExplicitlyInstalled) {
		err = e.Update(ctx, []string{stored}, OperationOptions{})
	}
	if err != nil {
		return "", err
	}
	return p.ID, nil
}

// ReleaseLocalMod uninstalls the content package identity that
// ImportLocalMod installed.
func (e *Engine) ReleaseLocalMod(ctx context.Context, identity string) error {
	return e.Uninstall(ctx, []string{identity}, OperationOptions{})
}

// Adopt records the content of the workspace that no installed package owns
// as explicitly installed content packages (prot/lip-workspace.7.scd,
// "Adoption") and returns the identities adopted.
func (e *Engine) Adopt(ctx context.Context) ([]string, error) {
	if err := ctx.Err(); err != nil {
		return nil, err
	}
	// The files of the server, which no package owns, are not known here:
	// a workspace of the server adopts nothing.
	if e.side != pkgmodel.SideClient {
		return []string{}, nil
	}
	platform, err := e.platform()
	if err != nil {
		return nil, err
	}
	ids, err := localcontent.Adopt(e.Dir, e.inst.Layout, platform, e.info)
	if err != nil {
		return nil, err
	}
	if ids == nil {
		ids = []string{}
	}
	return ids, nil
}

// platform is the platform of the workspace: Options.Platform, else the one
// that the state file records, else host.Platform().
func (e *Engine) platform() (string, error) {
	if e.opts.Platform != "" {
		return e.opts.Platform, nil
	}
	lf, ok, err := pkgfile.LoadWorkspace(e.Dir)
	if err != nil {
		return "", err
	}
	if ok {
		return lf.Platform, nil
	}
	return host.Platform(), nil
}

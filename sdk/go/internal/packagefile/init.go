package packagefile

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"io/fs"
	"os"
	"path/filepath"
	"strconv"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
)

// InitOptions configures Init (protocol/lip-pkg.1.scd, "lip pkg init").
type InitOptions struct {
	ID string `json:"id"`
}

func isTemplate(text string) bool {
	return strings.Contains(text, "{{") || strings.Contains(text, "{%")
}

func checkID(id string) string {
	if id == "" {
		return "id is required"
	}
	if isTemplate(id) {
		return ""
	}
	if err := ref.CheckModulePath(id); err != nil {
		var mp *ref.ModulePathError
		if errors.As(err, &mp) {
			return mp.Reason
		}
		return err.Error()
	}
	return ""
}

func newBlankObject(id string) *doc.Object {
	entry := doc.NewObject()
	entry.Set("side", sideServer)
	entry.Set("platform", "win-x64")
	variants := doc.NewObject()
	variants.Set("", []any{entry})
	root := doc.NewObject()
	root.Set(formatKey, json.Number(strconv.Itoa(formatVersion)))
	root.Set("id", id)
	root.Set("version", "0.1.0")
	root.Set("variants", variants)
	return root
}

// Init initializes lip.toml in directory (protocol/lip-pkg.1.scd, "lip pkg init").
func Init(ctx context.Context, directory string, options InitOptions) (*PackageFile, error) {
	if err := checkCtx(ctx); err != nil {
		return nil, err
	}
	id := options.ID
	if msg := checkID(id); msg != "" || isTemplate(id) {
		reason := "it is not a package id"
		if msg != "" {
			reason = msg
		}
		return nil, &liperr.Error{
			Code:    liperr.CodeInvalidArgument,
			Message: fmt.Sprintf("'%s' is not a package id (a Go module path, e.g. github.com/owner/repo): %s", id, reason),
		}
	}
	path := filepath.Join(directory, packageFileName)
	if info, err := os.Stat(path); err == nil {
		if info.IsDir() {
			return nil, &liperr.Error{
				Code: liperr.CodeOperationFailed,
				Message: fmt.Sprintf("A directory named %s exists in %s, so lip pkg init cannot write %s"+
					" there. Move or rename that directory and run 'lip pkg init' again.",
					packageFileName, directory, packageFileName),
			}
		}
		return nil, &liperr.Error{
			Code: liperr.CodeOperationFailed,
			Message: fmt.Sprintf("%s already exists in %s, and lip pkg init does not replace it. To edit"+
				" the package, change %s by hand; to start over, delete %s and run 'lip pkg init' again.",
				packageFileName, directory, packageFileName, packageFileName),
		}
	}
	text, err := doc.MarshalTOML(newBlankObject(id))
	if err != nil {
		return nil, &liperr.Error{Code: liperr.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	f, err := os.OpenFile(path, os.O_WRONLY|os.O_CREATE|os.O_EXCL, 0o644)
	if err != nil {
		if errors.Is(err, fs.ErrExist) {
			return nil, &liperr.Error{
				Code: liperr.CodeOperationFailed,
				Message: fmt.Sprintf("%s was created in %s by another program, and lip pkg init does not"+
					" replace it. Delete %s and run 'lip pkg init' again to start over.",
					packageFileName, directory, packageFileName),
				Err: err,
			}
		}
		return nil, &liperr.Error{Code: liperr.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	if _, err := f.Write(text); err != nil {
		f.Close()
		_ = os.Remove(path)
		return nil, &liperr.Error{Code: liperr.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	if err := f.Close(); err != nil {
		_ = os.Remove(path)
		return nil, &liperr.Error{Code: liperr.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	return Parse(text)
}

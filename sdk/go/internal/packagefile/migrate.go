package packagefile

import (
	"context"
	"errors"
	"fmt"
	"io/fs"
	"os"
	"path/filepath"

	"github.com/LiteLDev/lip/sdk/go/internal/compat"
	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgfile"
)

// Asker asks the user for values needed by Migrate and reports migration notes
// (protocol/lip-compatibility.7.scd, "lip pkg migrate").
type Asker interface {
	AskValid(question string, validate func(answer string) *string) *string
	Note(note string)
}

func compatAsker(answer Asker) compat.Asker {
	return func(question string, check func(string) string) (string, error) {
		if answer == nil {
			return "", &liperr.Error{
				Code:    liperr.CodeOperationFailed,
				Message: "cannot ask migration question without an Asker: " + question,
			}
		}
		res := answer.AskValid(question, func(a string) *string {
			if p := check(a); p != "" {
				return &p
			}
			return nil
		})
		if res == nil {
			return "", &liperr.Error{
				Code:    liperr.CodeOperationFailed,
				Message: "no answer provided for migration question: " + question,
			}
		}
		return *res, nil
	}
}

func migrateTooth(tooth []byte, ask compat.Asker) (text []byte, notes []string, err error) {
	t, err := compat.ParseToothJSON(tooth)
	if err != nil {
		code := liperr.CodeInvalidPackage
		var je *doc.JSONError
		var jfe *doc.JSONFileError
		if errors.As(err, &je) || errors.As(err, &jfe) {
			code = liperr.CodeJSONParse
		}
		return nil, nil, &liperr.Error{
			Code: code,
			Message: fmt.Sprintf("Cannot read %s, so it cannot be migrated; nothing was"+
				" changed. Fix the problem below, then run 'lip pkg migrate' again. %v", toothFileName, err),
			Err: err,
		}
	}
	root, err := doc.ParseJSON(tooth, toothFileName)
	if err != nil {
		return nil, nil, &liperr.Error{Code: liperr.CodeJSONParse, Message: err.Error(), Err: err}
	}
	document, notes, err := compat.MigrateTooth(t, ask)
	if err != nil {
		if liperr.CodeOf(err) == liperr.CodeOperationFailed {
			return nil, nil, err
		}
		return nil, nil, &liperr.Error{Code: liperr.CodeInvalidPackage, Message: err.Error(), Err: err}
	}
	notes = append(notes, compat.DroppedFields(root, t)...)
	restored := compat.RestoreTemplates(document, root)
	text, err = doc.MarshalTOML(restored)
	if err == nil {
		_, err = pkgfile.ParseTOML(text)
	}
	if err != nil {
		return nil, nil, &liperr.Error{
			Code: liperr.CodeInvalidPackage,
			Message: fmt.Sprintf("Cannot migrate %s: the converted file would not be a valid %s,"+
				" so nothing was changed. %v", toothFileName, packageFileName, err),
			Err: err,
		}
	}
	return text, notes, nil
}

// Migrate migrates tooth.json in directory to lip.toml
// (protocol/lip-compatibility.7.scd, "lip pkg migrate").
func Migrate(ctx context.Context, directory string, answer Asker) (*PackageFile, error) {
	if err := checkCtx(ctx); err != nil {
		return nil, err
	}
	packageFile := filepath.Join(directory, packageFileName)
	toothPath := filepath.Join(directory, toothFileName)
	if _, err := os.Stat(packageFile); err == nil {
		return nil, &liperr.Error{
			Code: liperr.CodeOperationFailed,
			Message: fmt.Sprintf("%s already exists, so this package repository already uses %s:"+
				" there is nothing to migrate.", packageFile, packageFileName),
		}
	}
	data, err := os.ReadFile(toothPath)
	if errors.Is(err, fs.ErrNotExist) {
		return nil, &liperr.Error{
			Code: liperr.CodeLocalNotFound,
			Message: fmt.Sprintf("There is no %s in %s. Run 'lip pkg migrate' in the root directory"+
				" of the package repository, the one that holds %s.", toothFileName, directory, toothFileName),
			Err: err,
		}
	}
	if err != nil {
		return nil, &liperr.Error{Code: liperr.CodeOperationFailed, Message: err.Error(), Err: err}
	}
	text, notes, err := migrateTooth(data, compatAsker(answer))
	if err != nil {
		return nil, err
	}

	temporary := packageFile + ".tmp"
	defer os.Remove(temporary)
	if err := os.WriteFile(temporary, text, 0o644); err != nil {
		return nil, &liperr.Error{
			Code:    liperr.CodeOperationFailed,
			Message: fmt.Sprintf("Cannot write the migrated %s to %s; %s was not changed: %v", packageFileName, packageFile, toothFileName, err),
			Err:     err,
		}
	}
	if err := os.Link(temporary, packageFile); err != nil {
		if errors.Is(err, fs.ErrExist) {
			return nil, &liperr.Error{
				Code:    liperr.CodeOperationFailed,
				Message: fmt.Sprintf("%s was created by another program meanwhile; %s was not changed.", packageFile, toothFileName),
				Err:     err,
			}
		}
		if _, statErr := os.Stat(packageFile); statErr == nil {
			return nil, &liperr.Error{
				Code:    liperr.CodeOperationFailed,
				Message: fmt.Sprintf("%s was created by another program meanwhile; %s was not changed.", packageFile, toothFileName),
			}
		}
		if err := os.Rename(temporary, packageFile); err != nil {
			return nil, &liperr.Error{
				Code:    liperr.CodeOperationFailed,
				Message: fmt.Sprintf("Cannot write the migrated %s to %s; %s was not changed: %v", packageFileName, packageFile, toothFileName, err),
				Err:     err,
			}
		}
	}

	if info, err := os.Stat(toothPath); err == nil && info.Mode().Perm()&0o200 == 0 {
		_ = os.Chmod(toothPath, info.Mode().Perm()|0o200)
	}
	if err := os.Remove(toothPath); err != nil {
		return nil, &liperr.Error{
			Code: liperr.CodeOperationFailed,
			Message: fmt.Sprintf("Wrote %s, but cannot delete %s. Delete %s yourself: %v",
				packageFile, toothPath, toothFileName, err),
			Err: err,
		}
	}
	if answer != nil {
		for _, n := range notes {
			answer.Note(n)
		}
	}
	return Parse(text)
}

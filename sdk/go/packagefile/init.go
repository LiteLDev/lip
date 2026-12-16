package packagefile

import (
	"errors"
	"fmt"
	"io/fs"
	"os"
	"path/filepath"

	"github.com/LiteLDev/lip/sdk/go/doc"
)

// Init writes lip.toml in a directory as lip pkg init does
// (prot/lip-pkg.1.scd, "lip pkg init"): a package file with exactly the
// members { "format": 4, "id": id, "version": "0.1.0", "variants": { "":
// [ { "side": "server", "platform": "win-x64" } ] } }. It fails, writing
// nothing, when id is not a package id, or when lip.toml exists. The host
// asks the user for id.
func Init(directory, id string) error {
	if p := CheckID(id); p != nil || IsTemplate(id) {
		reason := "it is not a package id"
		if p != nil && p.Detail != "" {
			reason = p.Detail
		}
		return fmt.Errorf("'%s' is not a package id (a Go module path, e.g. github.com/owner/repo): %s",
			id, reason)
	}
	path := filepath.Join(directory, FileName)
	if info, err := os.Stat(path); err == nil {
		if info.IsDir() {
			return fmt.Errorf("A directory named %s exists in %s, so lip pkg init cannot write %s"+
				" there. Move or rename that directory and run 'lip pkg init' again.",
				FileName, directory, FileName)
		}
		return fmt.Errorf("%s already exists in %s, and lip pkg init does not replace it. To edit"+
			" the package, change %s by hand; to start over, delete %s and run 'lip pkg init' again.",
			FileName, directory, FileName, FileName)
	}
	text, err := doc.MarshalTOML(NewDraft(id).ToJSON(nil))
	if err != nil {
		return err
	}
	f, err := os.OpenFile(path, os.O_WRONLY|os.O_CREATE|os.O_EXCL, 0o644)
	if err != nil {
		if errors.Is(err, fs.ErrExist) {
			return fmt.Errorf("%s was created in %s by another program, and lip pkg init does not"+
				" replace it. Delete %s and run 'lip pkg init' again to start over.",
				FileName, directory, FileName)
		}
		return err
	}
	if _, err := f.Write(text); err != nil {
		f.Close()
		_ = os.Remove(path)
		return err
	}
	if err := f.Close(); err != nil {
		_ = os.Remove(path)
		return err
	}
	return nil
}

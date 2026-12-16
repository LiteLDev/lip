package packagefile

import (
	"errors"
	"fmt"
	"io/fs"
	"os"
	"path/filepath"

	"github.com/LiteLDev/lip/sdk/go/compat"
	"github.com/LiteLDev/lip/sdk/go/doc"
	"github.com/LiteLDev/lip/sdk/go/pkgfile"
)

// Asker asks the user for a value that lip pkg migrate needs: it asks
// question until check returns "" for the answer, and returns that answer.
// It returns an error when the user cannot be asked (such as when standard
// input or standard error is not a terminal), which makes the migration
// fail, naming the value.
type Asker func(question string, check func(answer string) string) (string, error)

// MigrateTooth is the package file migrated from the text of a tooth.json
// of format 1, 2 or 3 (prot/lip-compatibility.7.scd, "lip pkg migrate"),
// written as TOML, with the notes on everything dropped or converted with
// another meaning. Missing values are asked for through ask.
func MigrateTooth(tooth []byte, ask Asker) (text []byte, notes []string, err error) {
	t, err := compat.ParseToothJSON(tooth)
	if err != nil {
		return nil, nil, fmt.Errorf("Cannot read %s, so it cannot be migrated; nothing was"+
			" changed. Fix the problem below, then run 'lip pkg migrate' again. %w", ToothFileName, err)
	}
	root, err := doc.ParseJSON(tooth, ToothFileName)
	if err != nil {
		return nil, nil, err
	}
	document, notes, err := compat.MigrateTooth(t, compat.Asker(ask))
	if err != nil {
		return nil, nil, err
	}
	notes = append(notes, compat.DroppedFields(root, t)...)
	restored := compat.RestoreTemplates(document, root)
	text, err = doc.MarshalTOML(restored)
	if err == nil {
		_, err = pkgfile.ParseTOML(text)
	}
	if err != nil {
		return nil, nil, fmt.Errorf("Cannot migrate %s: the converted file would not be a valid %s,"+
			" so nothing was changed. The value named below is a path in the converted %s, not in"+
			" your %s: find the value it was converted from among the variants and placements of"+
			" your file, fix it, and run 'lip pkg migrate' again. If that value looks right, this is"+
			" likely a lip bug: please report it at https://github.com/LiteLDev/lip/issues with the"+
			" file attached. %w", ToothFileName, FileName, FileName, ToothFileName, err)
	}
	return text, notes, nil
}

// Migrate migrates the tooth.json of a directory to a lip.toml as lip pkg
// migrate does (prot/lip-compatibility.7.scd, "lip pkg migrate"): it writes
// lip.toml atomically, through lip.toml.tmp, then deletes tooth.json, and
// returns the notes, which the host shows as warnings. When lip.toml
// exists, or tooth.json is missing or is not one that "tooth.json" reads,
// or a question cannot be asked, it fails and changes nothing.
func Migrate(directory string, ask Asker) ([]string, error) {
	packageFile := filepath.Join(directory, FileName)
	toothPath := filepath.Join(directory, ToothFileName)
	if _, err := os.Stat(packageFile); err == nil {
		return nil, fmt.Errorf("%s already exists, so this package repository already uses %s:"+
			" there is nothing to migrate.", packageFile, FileName)
	}
	data, err := os.ReadFile(toothPath)
	if errors.Is(err, fs.ErrNotExist) {
		return nil, fmt.Errorf("There is no %s in %s. Run 'lip pkg migrate' in the root directory"+
			" of the package repository, the one that holds %s.", ToothFileName, directory, ToothFileName)
	}
	if err != nil {
		return nil, err
	}
	text, notes, err := MigrateTooth(data, ask)
	if err != nil {
		return nil, err
	}

	// Written atomically: a lip.toml created meanwhile is not replaced, and
	// tooth.json is deleted only once lip.toml is in place.
	temporary := packageFile + ".tmp"
	defer os.Remove(temporary)
	if err := os.WriteFile(temporary, text, 0o644); err != nil {
		return nil, fmt.Errorf("Cannot write the migrated %s to %s; %s was not changed: %w",
			FileName, packageFile, ToothFileName, err)
	}
	if err := os.Link(temporary, packageFile); err != nil {
		if errors.Is(err, fs.ErrExist) {
			return nil, fmt.Errorf("%s was created by another program meanwhile; %s was not changed.",
				packageFile, ToothFileName)
		}
		// A file system without hard links: rename, unless lip.toml exists.
		if _, statErr := os.Stat(packageFile); statErr == nil {
			return nil, fmt.Errorf("%s was created by another program meanwhile; %s was not changed.",
				packageFile, ToothFileName)
		}
		if err := os.Rename(temporary, packageFile); err != nil {
			return nil, fmt.Errorf("Cannot write the migrated %s to %s; %s was not changed: %w",
				FileName, packageFile, ToothFileName, err)
		}
	}

	if info, err := os.Stat(toothPath); err == nil && info.Mode().Perm()&0o200 == 0 {
		_ = os.Chmod(toothPath, info.Mode().Perm()|0o200)
	}
	if err := os.Remove(toothPath); err != nil {
		return notes, fmt.Errorf("Wrote %s, but cannot delete %s. Delete %s yourself: lip reads %s"+
			" and ignores %s next to it: %w", packageFile, toothPath, ToothFileName, FileName,
			ToothFileName, err)
	}
	return notes, nil
}

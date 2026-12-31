package pkgfile

import (
	"encoding/json"
	"errors"
	"fmt"
	"path/filepath"
	"regexp"
	"sort"
	"strings"
	"unicode"

	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
	"github.com/LiteLDev/lip/sdk/go/internal/txn"
)

// This file ports LockStore: the
// state file <root>/.lip/state.json (protocol/state.json.5.scd,
// state.schema.json), a JSON file read and written through package doc.
// A workspace without the state file has no installed packages, unless
// it has a tooth_lock.json (protocol/lip-compatibility.7.scd, "tooth_lock.json"),
// which the first state file written replaces (CommitStaged).
//
// Writing goes through a staged file: StageWorkspace writes
// .lip/state.json.tmp, CommitStaged renames it over .lip/state.json
// (the commit point of an operation), DiscardStaged deletes it. Inside a
// transaction, pass StagedHooks to txn.Options and RecoverHooks to
// txn.RecoverWith, so that recovery commits the staged file as a normal commit does,
// tooth_lock.json deletion included.

// ToothLockFile is the tooth_lock.json of format 3 and earlier at the root of a workspace
// (ToothLockMigration.FileName).
const ToothLockFile = "tooth_lock.json"

// LockFormatError reports a state file that exists but cannot be read.
// Message is the user-facing message; Err is what is wrong. OtherFormat
// marks a state file written in a different format: its "format" is an
// integer other than 4, or its top level uses the older key names
// ("platform" for the side, "runtime" for the platform).
type LockFormatError struct {
	Message     string
	OtherFormat bool
	Err         error
}

func (e *LockFormatError) Error() string { return e.Message }
func (e *LockFormatError) Unwrap() error { return e.Err }

// ErrInvalidWorkspace is the cause of the error StageWorkspace returns for a
// state file that is not valid: a bug in the caller.
var ErrInvalidWorkspace = errors.New("pkgfile: invalid state file")

// invalidWorkspaceError is the ArgumentException of LockStore.Stage.
type invalidWorkspaceError struct{ err error }

func (e *invalidWorkspaceError) Error() string {
	return "The package manager was about to write an invalid state file, and did not write it. This is a bug in " +
		"lip. (Parameter 'lockFile')"
}
func (e *invalidWorkspaceError) Unwrap() []error { return []error{e.err, ErrInvalidWorkspace} }

var commitRegex = regexp.MustCompile(`^[0-9a-f]{40}$`)

// sha256Regex matches the backup of a file override.
var sha256Regex = regexp.MustCompile(`^[0-9a-f]{64}$`)

// WorkspaceStore reads and writes state files on a file system. The zero
// value uses the operating system.
type WorkspaceStore struct {
	// FS is the file system (txn.OS when nil).
	FS txn.FS
}

func (s WorkspaceStore) fs() txn.FS {
	if s.FS == nil {
		return txn.OS
	}
	return s.FS
}

func (s WorkspaceStore) fileExists(path string) bool {
	info, err := s.fs().Stat(path)
	return err == nil && !info.IsDir()
}

// normalizeRoot is LockStore.NormalizeRoot: the full path without a trailing
// separator.
func normalizeRoot(root string) (string, error) { return filepath.Abs(root) }

// WorkspacePath is the path of the state file, <root>/.lip/state.json.
func WorkspacePath(root string) (string, error) {
	r, err := normalizeRoot(root)
	if err != nil {
		return "", err
	}
	return filepath.Join(r, txn.MetaDirectory, txn.WorkspaceFile), nil
}

// LoadWorkspace is LoadWorkspace on the operating system.
func LoadWorkspace(root string) (*pkgmodel.LockFile, bool, error) {
	return WorkspaceStore{}.LoadWorkspace(root)
}

// SaveWorkspace is SaveWorkspace on the operating system.
func SaveWorkspace(root string, lf *pkgmodel.LockFile) error {
	return WorkspaceStore{}.SaveWorkspace(root, lf)
}

// StageWorkspace is StageWorkspace on the operating system.
func StageWorkspace(root string, lf *pkgmodel.LockFile) error {
	return WorkspaceStore{}.StageWorkspace(root, lf)
}

// CommitStaged is CommitStaged on the operating system.
func CommitStaged(root string) error { return WorkspaceStore{}.CommitStaged(root) }

// DiscardStaged is DiscardStaged on the operating system.
func DiscardStaged(root string) error { return WorkspaceStore{}.DiscardStaged(root) }

// RecoverHooks is RecoverHooks on the operating system.
func RecoverHooks(root string) txn.RecoverOptions { return WorkspaceStore{}.RecoverHooks(root) }

// LoadWorkspace is LockStore.Load: the state file of root, and whether it
// exists (nil, false, nil when it does not). A state file that exists but
// cannot be read is a *txn.Error; one that is not valid a *LockFormatError.
// Manifests are kept as read (*doc.Object).
func (s WorkspaceStore) LoadWorkspace(root string) (*pkgmodel.LockFile, bool, error) {
	path, err := WorkspacePath(root)
	if err != nil {
		return nil, false, err
	}
	var data []byte
	exists := false
	txn.ReadState(func() {
		if exists = s.fileExists(path); exists {
			data, err = s.fs().ReadFile(path)
		}
	})
	if !exists {
		return nil, false, nil
	}
	if err != nil {
		return nil, false, &txn.Error{Msg: fmt.Sprintf("Cannot read the state file '%s'.", path), Err: err}
	}
	lf, err := ParseWorkspace(data, path)
	if err != nil {
		return nil, false, err
	}
	return lf, true, nil
}

// ParseWorkspace is LockStore.Parse: reads the bytes of a state file;
// path names it in messages. The error is a *LockFormatError.
func ParseWorkspace(data []byte, path string) (*pkgmodel.LockFile, error) {
	otherFormat := false
	lf, err := func() (*pkgmodel.LockFile, error) {
		v, err := doc.ParseJSONFile(data)
		if err != nil {
			return nil, err
		}
		root, ok := v.(*doc.Object)
		if !ok {
			return nil, lockErr("The file is not a JSON object.", nil)
		}
		format, ok := Format(root)
		if !ok || format != pkgmodel.Format {
			otherFormat = ok
			is := "missing or not a number"
			if ok {
				is = fmt.Sprint(format)
			}
			return nil, lockErr(fmt.Sprintf("\"%s\" is %s, but this version of the package manager reads only %d. If another"+
				" version of the package manager wrote the file, use that version.", pkgmodel.FormatKey, is, pkgmodel.Format), nil)
		}
		if UsesOldKeys(root) {
			otherFormat = true
			return nil, lockErr("The file "+OldKeysMessage+".", nil)
		}

		// "commit" is omitted, not null, for a package that is not from a remote
		// repository.
		if packages, ok := root.Get("packages"); ok {
			if arr, ok := packages.([]any); ok {
				for i, p := range arr {
					o, ok := p.(*doc.Object)
					if !ok {
						continue
					}
					if c, ok := o.Get("commit"); ok {
						if _, ok := c.(string); !ok {
							return nil, lockErr(fmt.Sprintf("packages[%d].commit is %s, but it must be a string of"+
								" 40 lowercase hexadecimal digits, or be left out.", i, valueKind(c)), nil)
						}
					}
				}
			}
		}

		raw, err := deserializeLock(root)
		if err != nil {
			return nil, err
		}
		if err := validateRead(raw); err != nil {
			return nil, err
		}
		return ReadLegacyServer(raw.toModel())
	}()
	if err == nil {
		return lf, nil
	}
	if otherFormat {
		return nil, &LockFormatError{OtherFormat: true, Err: err, Message: fmt.Sprintf("The state file"+
			" '%s' was written by a different version of the package manager, so this the package manager cannot tell which packages"+
			" are installed.", path)}
	}
	return nil, &LockFormatError{Err: err, Message: fmt.Sprintf("The state file '%s' is invalid, so the package manager"+
		" cannot tell which packages are installed. If you edited it by hand, undo the change; if you"+
		" have a copy of the file, restore it.", path)}
}

func lockErr(msg string, inner error) error { return &LockFormatError{Message: msg, Err: inner} }

// valueKind is JsonValueKind.ToString().ToLowerInvariant().
func valueKind(v any) string {
	switch t := v.(type) {
	case *doc.Object:
		return "object"
	case []any:
		return "array"
	case string:
		return "string"
	case json.Number:
		return "number"
	case bool:
		if t {
			return "true"
		}
		return "false"
	default:
		return "null"
	}
}

func (lf *lockFile) toModel() *pkgmodel.LockFile {
	out := &pkgmodel.LockFile{Format: pkgmodel.Format, Side: lf.side, Platform: lf.platform, Game: lf.game,
		Packages: make([]pkgmodel.LockedPackage, len(lf.packages))}
	for i, p := range lf.packages {
		files := make([]string, len(p.files))
		for j, f := range p.files {
			files[j] = *f
		}
		var assetData map[string]json.RawMessage
		if len(p.assetData) > 0 {
			assetData = make(map[string]json.RawMessage, len(p.assetData))
			for k, v := range p.assetData {
				assetData[k] = append(json.RawMessage(nil), v...)
			}
		}
		// Backward-compat normalization (protocol/state.json.5.scd): when reading a
		// legacy state file with top-level "worlds" and no asset_data["mcworld"],
		// normalize into asset_data["mcworld"] = {"worlds": <worlds>}.
		if len(p.worlds) > 0 {
			if _, has := assetData["mcworld"]; !has {
				if assetData == nil {
					assetData = map[string]json.RawMessage{}
				}
				raw, _ := json.Marshal(struct {
					Worlds []string `json:"worlds"`
				}{Worlds: p.worlds})
				assetData["mcworld"] = json.RawMessage(raw)
			}
		}
		lp := pkgmodel.LockedPackage{Manifest: p.manifest, Variant: p.variant, Explicit: p.explicit,
			Ref: p.ref, Files: files, AssetData: assetData, HooksConfirmed: p.hooksConfirmed}
		for _, o := range p.overrides {
			lp.Overrides = append(lp.Overrides, pkgmodel.FileOverride{Path: o.path, Owner: o.owner,
				Backup: o.backup, Executable: o.executable})
		}
		if p.commit != nil {
			lp.Commit = *p.commit
		}
		out.Packages[i] = lp
	}
	return out
}

// validateRead is LockStore.Validate on a deserialized state file, which
// may hold null packages and null files.
func validateRead(lf *lockFile) error {
	if err := validateEnvironment(lf.side, lf.platform); err != nil {
		return err
	}
	if err := validateGame(lf.side, lf.game); err != nil {
		return err
	}
	for i, p := range lf.packages {
		if p == nil {
			return lockErr(fmt.Sprintf("packages[%d] is null, but it must be an object.", i), nil)
		}
		at := fmt.Sprintf("packages[%d]", i)
		for j, f := range p.files {
			if f == nil {
				return lockErr(fmt.Sprintf("%s.files[%d] is null, but it must be a workspace-relative path.", at, j), nil)
			}
		}
		for j, o := range p.overrides {
			if o == nil {
				return lockErr(fmt.Sprintf("%s.overrides[%d] is null, but it must be an object.", at, j), nil)
			}
		}
		if err := validatePackage(at, p.manifest, p.variant, p.commit); err != nil {
			return err
		}
		for j, o := range p.overrides {
			if err := validateOverride(fmt.Sprintf("%s.overrides[%d]", at, j), o.path, o.owner, o.backup); err != nil {
				return err
			}
		}
	}
	return nil
}

// validateOverride checks an item of a package's "overrides".
func validateOverride(at, path, owner, backup string) error {
	switch {
	case path == "":
		return lockErr(fmt.Sprintf("%s.path is missing or empty.", at), nil)
	case owner == "":
		return lockErr(fmt.Sprintf("%s.owner is missing or empty.", at), nil)
	case !sha256Regex.MatchString(backup):
		return lockErr(fmt.Sprintf("%s.backup is \"%s\", but it must be 64 lowercase hexadecimal digits.", at,
			backup), nil)
	}
	return nil
}

func validateEnvironment(side, platform string) error {
	if !IsSide(side) {
		return lockErr(fmt.Sprintf("\"side\" is \"%s\", but it must be \"server\" or \"client\".", side), nil)
	}
	if platform == "" {
		return lockErr("\"platform\" is missing or empty, but it must be a runtime identifier such as"+
			" \"win-x64\".", nil)
	}
	return nil
}

// gameBuildRegex is the pattern of game.build in state.schema.json.
var gameBuildRegex = regexp.MustCompile(`^[vV]?[0-9]+\.[0-9]+\.[0-9]+(\.[0-9]+)?$`)

// validateGame checks the "game" of a state file (protocol/state.json.5.scd,
// game); nil is none.
func validateGame(side string, g *pkgmodel.LockedGame) error {
	if g == nil {
		return nil
	}
	if !gameBuildRegex.MatchString(g.Build) {
		return lockErr(fmt.Sprintf("game.build is \"%s\", but it must be a build of the game such as"+
			" \"1.21.130.3\".", g.Build), nil)
	}
	switch g.BuildHint {
	case "":
	case "windows", "linux":
		if side == pkgmodel.SideClient {
			return lockErr(fmt.Sprintf("game.build_hint is \"%s\", but the game of an instance has the build"+
				" hint \"\".", g.BuildHint), nil)
		}
	default:
		return lockErr(fmt.Sprintf("game.build_hint is \"%s\", but it must be \"\", \"windows\" or"+
			" \"linux\".", g.BuildHint), nil)
	}
	return nil
}

// ReadLegacyServer reads the packages of github.com/LiteLDev/bds that
// earlier versions of lip recorded (protocol/lip-compatibility.7.scd, "Packages
// of the server"): lf without them, with the game that such a package stands
// for unless lf records one. Their files are those of the server, which no
// package owns. Two such packages are a *LockFormatError. LoadWorkspace and
// ParseWorkspace read every state file so; a state file derived from a
// tooth_lock.json is read so by its reader.
func ReadLegacyServer(lf *pkgmodel.LockFile) (*pkgmodel.LockFile, error) {
	linux, err := readLinuxX64(lf)
	if err != nil {
		return nil, err
	}
	var server *pkgmodel.LockedPackage
	kept := lf.Packages[:0:0]
	for i := range lf.Packages {
		p := &lf.Packages[i]
		if !isServerRecord(p) {
			kept = append(kept, *p)
			continue
		}
		if server != nil {
			return nil, lockErr(fmt.Sprintf("packages[%d] is a second package of %s, the server that earlier"+
				" versions of the package manager installed as a package; a state file records at most one.",
				i, pkgmodel.BDSID), nil)
		}
		server = p
	}
	if server == nil {
		return lf, nil
	}
	lf.Packages = kept
	if lf.Game == nil {
		// A game the state file cannot record (a version that is no build)
		// is left unrecorded.
		entryVariant, entryPlatform := server.Variant, lf.Platform
		if linux {
			entryVariant, entryPlatform = "", linuxX64
		}
		if g := legacyServerGame(lf, server, entryVariant, entryPlatform); validateGame(lf.Side, g) == nil {
			lf.Game = g
		}
	}
	return lf, nil
}

// linuxX64 is the platform of the workspaces of the server that earlier
// versions of lip installed for Linux.
const linuxX64 = "linux-x64"

// isServerRecord reports whether a recorded package is one of
// github.com/LiteLDev/bds, a remote repository source compared ASCII
// case-insensitively.
func isServerRecord(p *pkgmodel.LockedPackage) bool {
	source, _, ok := ref.TryParse(p.Ref, false)
	return ok && source.Kind == ref.KindSpec && strings.EqualFold(source.Target, pkgmodel.BDSID)
}

// readLinuxX64 reads a state file of the server whose platform is
// "linux-x64" (protocol/lip-compatibility.7.scd, "Workspaces of linux-x64") as
// the one with the platform "win-x64" in which the package of
// github.com/LiteLDev/bds without a variant has the variant "linux"; true
// when it did. Any other package, or such a package whose variants[""] has
// no entry of the server for "linux-x64", fails: lip installs packages for
// "win-x64" only.
func readLinuxX64(lf *pkgmodel.LockFile) (bool, error) {
	if lf.Platform != linuxX64 || lf.Side != pkgmodel.SideServer {
		return false, nil
	}
	for i := range lf.Packages {
		p := &lf.Packages[i]
		ok := isServerRecord(p) && p.Variant == ""
		if ok {
			d, err := Parse(p.Manifest)
			ok = err == nil && d.SelectEntry("", pkgmodel.SideServer, linuxX64) != nil
		}
		if !ok {
			return false, lockErr(fmt.Sprintf("packages[%d], %s, was installed for the platform \"%s\", but"+
				" the package manager installs packages for \"win-x64\" only. Uninstall it with the version of"+
				" the package manager that installed it, or set up the workspace again.", i,
				describePackage(p.Manifest, p.Variant), linuxX64), nil)
		}
		p.Variant = "linux"
	}
	lf.Platform = "win-x64"
	return true, nil
}

// legacyServerGame is the game that a package of github.com/LiteLDev/bds
// stands for: the build B of the first URL of the first asset of its entry
// of entryVariant for entryPlatform when that URL ends with
// "/bedrock-server-B.zip", else its version; the build hint "linux" for its
// variant "linux", else "windows".
func legacyServerGame(lf *pkgmodel.LockFile, p *pkgmodel.LockedPackage, entryVariant, entryPlatform string) *pkgmodel.LockedGame {
	g := &pkgmodel.LockedGame{Build: stringMember(p.Manifest, "version"), BuildHint: "windows"}
	switch {
	case lf.Side == pkgmodel.SideClient:
		g.BuildHint = ""
	case p.Variant == "linux":
		g.BuildHint = "linux"
	}
	if d, err := Parse(p.Manifest); err == nil {
		if e := d.SelectEntry(entryVariant, lf.Side, entryPlatform); e != nil && len(e.Assets) > 0 &&
			len(e.Assets[0].URLs) > 0 {
			u := e.Assets[0].URLs[0]
			if i := strings.LastIndex(u, "/bedrock-server-"); i >= 0 && strings.HasSuffix(u, ".zip") {
				if b := strings.TrimSuffix(u[i+len("/bedrock-server-"):], ".zip"); gameBuildRegex.MatchString(b) {
					g.Build = b
				}
			}
		}
	}
	return g
}

func validatePackage(at string, manifest any, variant string, commit *string) error {
	if variant != "" && !ref.IsValidVariant(variant) {
		return lockErr(fmt.Sprintf("%s.variant is \"%s\", which is not a valid variant name.", at, variant), nil)
	}
	if _, ok := manifest.(*doc.Object); !ok {
		return lockErr(fmt.Sprintf("%s.manifest is %s, but it must be the package file of the package, a"+
			" mapping.", at, valueKind(manifest)), nil)
	}
	if _, err := Parse(manifest); err != nil {
		return lockErr(fmt.Sprintf("%s.manifest, the package file of %s, is not a valid package file.", at,
			describePackage(manifest, variant)), err)
	}
	if commit != nil && !commitRegex.MatchString(*commit) {
		return lockErr(fmt.Sprintf("%s.commit is \"%s\", but it must be 40 lowercase hexadecimal digits.", at,
			*commit), nil)
	}
	return nil
}

// ValidateWorkspace is LockStore.Validate: checks what state.schema.json
// requires of a state file beyond its shape. The error is a
// *LockFormatError. A nil Packages or Files is an empty array; a Commit of ""
// is an absent one.
func ValidateWorkspace(lf *pkgmodel.LockFile) error {
	if lf.Format != pkgmodel.Format {
		return lockErr(fmt.Sprintf("\"%s\" is %d, but it must be %d.", pkgmodel.FormatKey, lf.Format,
			pkgmodel.Format), nil)
	}
	if err := validateEnvironment(lf.Side, lf.Platform); err != nil {
		return err
	}
	if err := validateGame(lf.Side, lf.Game); err != nil {
		return err
	}
	for i := range lf.Packages {
		p := &lf.Packages[i]
		var commit *string
		if p.Commit != "" {
			commit = &p.Commit
		}
		at := fmt.Sprintf("packages[%d]", i)
		if err := validatePackage(at, p.Manifest, p.Variant, commit); err != nil {
			return err
		}
		for j, o := range p.Overrides {
			if err := validateOverride(fmt.Sprintf("%s.overrides[%d]", at, j), o.Path, o.Owner, o.Backup); err != nil {
				return err
			}
		}
		for k, raw := range p.AssetData {
			v, err := doc.ParseJSONFile(raw)
			if err != nil {
				return lockErr(fmt.Sprintf("%s.asset_data.%s is not valid JSON.", at, k), err)
			}
			if _, ok := v.(*doc.Object); !ok {
				return lockErr(fmt.Sprintf("%s.asset_data.%s is %s, but it must be an object.", at, k, valueKind(v)), nil)
			}
		}
	}
	return nil
}

// stringMember is LockedPackage.StringMember.
func stringMember(manifest any, name string) string {
	if o, ok := manifest.(*doc.Object); ok {
		if v, ok := o.Get(name); ok {
			if s, ok := v.(string); ok {
				return s
			}
		}
	}
	return ""
}

// describePackage is LockStore.DescribePackage: the identity and version of a
// package for messages, as far as its manifest tells.
func describePackage(manifest any, variant string) string {
	id := stringMember(manifest, "id")
	if id == "" {
		return "a package"
	}
	return strings.TrimRightFunc(ref.Identity(id, variant)+" "+stringMember(manifest, "version"), unicode.IsSpace)
}

// MarshalWorkspace is the bytes LockStore.Stage writes for a state file:
// format, side, platform, game (left out when nil; its build_hint left out
// when "") and packages; for each package its manifest (as
// it is), variant, explicit, ref, commit (left out when ""), files,
// asset_data (left out when empty), hooks_confirmed (left out when "") and
// overrides (left out when empty; an override's executable left out when
// false). Top-level worlds is never emitted.
func MarshalWorkspace(lf *pkgmodel.LockFile) []byte {
	root := doc.NewObject()
	root.Set(pkgmodel.FormatKey, json.Number(fmt.Sprint(lf.Format)))
	root.Set("side", lf.Side)
	root.Set("platform", lf.Platform)
	if lf.Game != nil {
		game := doc.NewObject()
		game.Set("build", lf.Game.Build)
		if lf.Game.BuildHint != "" {
			game.Set("build_hint", lf.Game.BuildHint)
		}
		root.Set("game", game)
	}
	packages := make([]any, len(lf.Packages))
	for i, p := range lf.Packages {
		o := doc.NewObject()
		o.Set("manifest", p.Manifest)
		o.Set("variant", p.Variant)
		o.Set("explicit", p.Explicit)
		o.Set("ref", p.Ref)
		if p.Commit != "" {
			o.Set("commit", p.Commit)
		}
		files := make([]any, len(p.Files))
		for j, f := range p.Files {
			files[j] = f
		}
		o.Set("files", files)
		if len(p.AssetData) > 0 {
			keys := make([]string, 0, len(p.AssetData))
			for k := range p.AssetData {
				keys = append(keys, k)
			}
			sort.Strings(keys)
			ad := doc.NewObject()
			for _, k := range keys {
				if v, err := doc.ParseJSONFile(p.AssetData[k]); err == nil {
					ad.Set(k, v)
				}
			}
			if ad.Len() > 0 {
				o.Set("asset_data", ad)
			}
		}
		if p.HooksConfirmed != "" {
			o.Set("hooks_confirmed", p.HooksConfirmed)
		}
		if len(p.Overrides) > 0 {
			overrides := make([]any, len(p.Overrides))
			for j, ov := range p.Overrides {
				item := doc.NewObject()
				item.Set("path", ov.Path)
				item.Set("owner", ov.Owner)
				item.Set("backup", ov.Backup)
				if ov.Executable {
					item.Set("executable", true)
				}
				overrides[j] = item
			}
			o.Set("overrides", overrides)
		}
		packages[i] = o
	}
	root.Set("packages", packages)
	return doc.MarshalJSONFile(root)
}

// SaveWorkspace is LockStore.Save: StageWorkspace, then CommitStaged. It is
// for writes outside a transaction.
func (s WorkspaceStore) SaveWorkspace(root string, lf *pkgmodel.LockFile) error {
	if err := s.StageWorkspace(root, lf); err != nil {
		return err
	}
	return s.CommitStaged(root)
}

// StageWorkspace is LockStore.Stage: writes the state file to
// <root>/.lip/state.json.tmp, replacing an earlier staged one, creating
// .lip (hidden) when needed. A state file that is not valid is not
// written: the error is a bug of the caller (errors.Is ErrInvalidWorkspace).
func (s WorkspaceStore) StageWorkspace(root string, lf *pkgmodel.LockFile) error {
	if err := ValidateWorkspace(lf); err != nil {
		return &invalidWorkspaceError{err}
	}
	r, err := normalizeRoot(root)
	if err != nil {
		return err
	}
	if err := txn.EnsureMetaDirFS(s.fs(), r); err != nil {
		return err
	}
	temp := filepath.Join(r, txn.MetaDirectory, txn.StagedFile)
	if err := s.fs().WriteFile(temp, MarshalWorkspace(lf)); err != nil {
		if s.fileExists(temp) {
			// A staged state file is never read, and the next save replaces it.
			_ = s.fs().Remove(temp)
		}
		return &txn.Error{Msg: fmt.Sprintf("Cannot write the new state file '%s'.", temp), Err: err}
	}
	return nil
}

// CommitStaged is LockStore.CommitStaged: moves the staged state file into
// place in one rename, the point at which an operation commits. It does
// nothing when none is staged, and fails only when the file was not moved.
//
// The first state file of a workspace whose state file was derived
// from its tooth_lock.json replaces it: when no state file existed and
// tooth_lock.json is one protocol/lip-compatibility.7.scd, "tooth_lock.json"
// reads, tooth_lock.json is deleted (best effort) once the state file is in
// place.
func (s WorkspaceStore) CommitStaged(root string) error {
	r, err := normalizeRoot(root)
	if err != nil {
		return err
	}
	path := filepath.Join(r, txn.MetaDirectory, txn.WorkspaceFile)
	temp := filepath.Join(r, txn.MetaDirectory, txn.StagedFile)
	if !s.fileExists(temp) {
		return nil
	}
	migrated := !s.fileExists(path) && s.toothLockReadable(r)
	if err := txn.CommitStaged(s.fs(), r); err != nil {
		return err
	}
	if migrated {
		// The state file is in place; what follows must not fail the
		// operation. A tooth_lock.json is not read once the state file
		// exists.
		_ = s.fs().Remove(filepath.Join(r, ToothLockFile))
	}
	return nil
}

// DiscardStaged is LockStore.DiscardStaged: deletes the staged workspace
// file, if any.
func (s WorkspaceStore) DiscardStaged(root string) error {
	r, err := normalizeRoot(root)
	if err != nil {
		return err
	}
	return txn.DiscardStaged(s.fs(), r)
}

// StagedHooks are CommitStaged and DiscardStaged of root, for
// txn.Options.CommitStaged and txn.Options.DiscardStaged.
func (s WorkspaceStore) StagedHooks(root string) (commit, discard func() error) {
	return func() error { return s.CommitStaged(root) }, func() error { return s.DiscardStaged(root) }
}

// RecoverHooks are the txn.RecoverOptions with which recovery commits or
// discards the staged state file (CommitStaged, with its
// tooth_lock.json deletion, and DiscardStaged), on the store's file system.
func (s WorkspaceStore) RecoverHooks(root string) txn.RecoverOptions {
	commit, discard := s.StagedHooks(root)
	return txn.RecoverOptions{FS: s.FS, CommitLock: commit, DiscardLock: discard}
}

// toothLockReadable is ToothLockMigration.Read(fs, root) is not null
// : <root>/tooth_lock.json
// is strict JSON, an object with format_version 3 and an array "packages" of
// objects with "manifest" (an object with format_version 1, 2 or 3),
// "variant" (a string), "locked" (a boolean) and "files" (an array of
// strings). A missing or unreadable file is not.
func (s WorkspaceStore) toothLockReadable(root string) bool {
	path := filepath.Join(root, ToothLockFile)
	if !s.fileExists(path) {
		return false
	}
	data, err := s.fs().ReadFile(path)
	if err != nil {
		return false
	}
	v, err := doc.ParseJSON(data, ToothLockFile)
	if err != nil {
		return false
	}
	if f, ok := IntegerMember(v, "format_version"); !ok || f != 3 {
		return false
	}
	packages, ok := v.(*doc.Object).Get("packages")
	if !ok {
		return false
	}
	arr, ok := packages.([]any)
	if !ok {
		return false
	}
	for _, p := range arr {
		o, ok := p.(*doc.Object)
		if !ok {
			return false
		}
		manifest, ok := o.Get("manifest")
		if !ok {
			return false
		}
		if f, ok := IntegerMember(manifest, "format_version"); !ok || f < 1 || f > 3 {
			return false
		}
		if variant, ok := o.Get("variant"); !ok {
			return false
		} else if _, ok := variant.(string); !ok {
			return false
		}
		if locked, ok := o.Get("locked"); !ok {
			return false
		} else if _, ok := locked.(bool); !ok {
			return false
		}
		files, ok := o.Get("files")
		if !ok {
			return false
		}
		list, ok := files.([]any)
		if !ok {
			return false
		}
		for _, f := range list {
			if _, ok := f.(string); !ok {
				return false
			}
		}
	}
	return true
}

package install

import (
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
)

// FileOwners is which package owns each file of the workspace while an
// operation is planned or applied (protocol/lip-workspace.7.scd, "Installing and
// uninstalling"): the files of the installed packages, less those of the
// packages uninstalled so far, and the files written so far. Each path holds a
// stack of owners in installation order, so that overriding a file pushes the
// overriding package on top and releasing it restores the previous owner. Paths
// are workspace-relative, '/'-separated and by their long names
// (Installer.Owners); they are compared ignoring case on Windows.
type FileOwners struct {
	owners map[string][]string // pathKey -> identities, the active owner last
	// paths are the pathKeys each package (by folded identity) may own.
	paths map[string]map[string]struct{}
	// hooksRan: a hook command of the operation ran.
	hooksRan bool
}

// NewFileOwners returns owners of no file.
func NewFileOwners() *FileOwners {
	return &FileOwners{owners: map[string][]string{}, paths: map[string]map[string]struct{}{}}
}

func (o *FileOwners) note(key, identity string) {
	id := ref.Fold(identity)
	set := o.paths[id]
	if set == nil {
		set = map[string]struct{}{}
		o.paths[id] = set
	}
	set[key] = struct{}{}
}

// OwnerOf is the identity of the active package owning the file; false when
// no package owns it.
func (o *FileOwners) OwnerOf(path string) (string, bool) {
	return o.ownerOfKey(pathKey(path), "")
}

// ownerOfKey is the active owner of a pathKey other than the package except.
func (o *FileOwners) ownerOfKey(key, except string) (string, bool) {
	stack := o.owners[key]
	for i := len(stack) - 1; i >= 0; i-- {
		if except == "" || !ref.NamesEqual(stack[i], except) {
			return stack[i], true
		}
	}
	return "", false
}

// TryAdd records that the package owns the file, unless a package owns it
// already.
func (o *FileOwners) TryAdd(path, identity string) {
	key := pathKey(path)
	if len(o.owners[key]) == 0 {
		o.owners[key] = []string{identity}
		o.note(key, identity)
	}
}

// Add records that the package is now the active owner of the file: it moves
// to the top of the path's stack of owners.
func (o *FileOwners) Add(path, identity string) {
	key := pathKey(path)
	stack := o.owners[key]
	if len(stack) > 0 {
		stack = without(stack, identity)
	}
	o.owners[key] = append(stack, identity)
	o.note(key, identity)
}

// ReleasePath removes the package from the owners of one path, so that the
// previous owner, if any, owns it again.
func (o *FileOwners) ReleasePath(path, identity string) {
	o.releaseKey(pathKey(path), identity)
}

func (o *FileOwners) releaseKey(key, identity string) {
	stack, ok := o.owners[key]
	if !ok {
		return
	}
	if stack = without(stack, identity); len(stack) == 0 {
		delete(o.owners, key)
	} else {
		o.owners[key] = stack
	}
}

// Release records that the package owns no file any more, as it has been
// uninstalled, restoring the owners below it.
func (o *FileOwners) Release(identity string) {
	id := ref.Fold(identity)
	for key := range o.paths[id] {
		o.releaseKey(key, identity)
	}
	delete(o.paths, id)
}

// without is stack less the entries naming identity.
func without(stack []string, identity string) []string {
	out := stack[:0:0]
	for _, owner := range stack {
		if !ref.NamesEqual(owner, identity) {
			out = append(out, owner)
		}
	}
	return out
}

// Owners is the owners of the files of the installed packages
// (protocol/lip-workspace.7.scd, "Installing and uninstalling"), by the long names
// of the files. Packages are recorded in installation order, so that a package
// that overrode a file of another is its active owner.
func (in *Installer) Owners(root string, packages []pkgmodel.LockedPackage) *FileOwners {
	full := absRoot(root)
	names := make(spellingCache)
	owners := NewFileOwners()
	for i := range packages {
		identity := LockedIdentity(&packages[i])
		for _, recorded := range packages[i].Files {
			file := normalizeRelative(recorded)
			if long, ok := in.resolveName(full, file, names); ok {
				file = long
			}
			owners.Add(file, identity)
		}
	}
	return owners
}

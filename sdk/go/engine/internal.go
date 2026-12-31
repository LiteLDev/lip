package engine

import (
	"fmt"

	"github.com/LiteLDev/lip/sdk/go/internal/install"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
)

// The packages of levimc.internal (pkgmodel.InternalDomain): the content
// packages "levimc.internal/<type>/<key>" a launcher defines itself for a
// mod, pack, add-on or world it imports or adopts, whose archive it keeps in
// the workspace (.lip/local/<sha256>) and records as the source of the
// package. They are in no repository: a source naming one resolves only to
// the installed copy, rebuilt from the state file, and never goes to the
// network.

// resolveInternal is step 1 and 2 for a content package of levimc.internal:
// the installed package of its identity, as the state file records it. No
// archive is read (protocol/lip-workspace.7.scd, "Content packages").
func (r *resolver) resolveInternal(w *walk) (*candidate, error) {
	source := w.source
	var c *candidate
	var err error
	if r.installedContent != nil {
		c, err = r.installedContent[ref.Fold(ref.Identity(source.Target, source.Variant))].get()
	}
	if err != nil {
		w.report(source.String(), err.Error(), err)
		return nil, nil
	}
	if c == nil {
		w.report(source.String(), fmt.Sprintf("it is a content package of %s, which comes only from a file"+
			" imported into this instance and is never downloaded; it is not installed here, so import the"+
			" file again", pkgmodel.InternalDomain), nil)
		return nil, nil
	}
	if w.rng != nil && !w.rng.Contains(c.version) {
		w.report(c.archive.Key, fmt.Sprintf("version %s does not satisfy %s", c.version, w.rng), nil)
		return nil, nil
	}
	if r.unfitInstalled(w, c) {
		return nil, nil
	}
	resolved := c.withSource(r, source)
	if resolved.recordRef == "" {
		resolved.recordRef = c.source.String()
	}
	return resolved, nil
}

type contentCandidate struct {
	c   *candidate
	err error
}

func (c contentCandidate) get() (*candidate, error) { return c.c, c.err }

// installedContent are the installed content packages, rebuilt from the
// state file, by folded identity.
func (ws *workspace) installedContent() map[string]contentCandidate {
	var out map[string]contentCandidate
	for i := range ws.lock.Packages {
		p := &ws.lock.Packages[i]
		if !pkgmodel.IsInternalID(stringMember(p.Manifest, "id")) {
			continue
		}
		if out == nil {
			out = map[string]contentCandidate{}
		}
		c, err := ws.candidate(p)
		out[ref.Fold(install.LockedIdentity(p))] = contentCandidate{c, err}
	}
	return out
}

// installedLocalSources are the sources of the installed packages of an id
// that a local path names.
func installedLocalSources(packages []pkgmodel.LockedPackage, id string) []ref.Ref {
	var out []ref.Ref
	for i := range packages {
		p := &packages[i]
		if !ref.NamesEqual(stringMember(p.Manifest, "id"), id) {
			continue
		}
		if source, _, ok := ref.TryParse(p.Ref, true); ok && source.Kind == ref.KindFile {
			out = append(out, source)
		}
	}
	return out
}

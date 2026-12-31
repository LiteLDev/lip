package engine

import (
	"context"
	"fmt"
	"os"
	"path/filepath"
	"runtime"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/graph"
	"github.com/LiteLDev/lip/sdk/go/internal/install"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
	"github.com/LiteLDev/lip/sdk/go/internal/semver"
)

// installedSet is what one operation knows of the installed packages: their
// index by identity, and their package files and candidates, each built once.
// It is used by the goroutine of the operation only.
type installedSet struct {
	index      map[string]int // folded identity -> index in the state file
	documents  map[*doc.Object]parsedManifest
	candidates map[*pkgmodel.LockedPackage]builtCandidate
	build      func(p *pkgmodel.LockedPackage) (*candidate, error)
	// reusable: the environment of the operation is that of the state file,
	// so installed packages satisfy dependencies and requests locally.
	reusable bool
	// checkGame: the operation chooses a game, which a locally reused
	// dependency must fit.
	checkGame bool
	// byIdentity: an uninstall that resolves matches dependencies to the
	// installed packages by identity, whatever their source.
	byIdentity bool
	// inSolve: compat_legacy_variants.go.
	inSolve map[string]graph.Candidate
}

type parsedManifest struct {
	doc *pkgmodel.Document
	err error
}

type builtCandidate struct {
	c   *candidate
	err error
}

func (e *Engine) newInstalledSet(ctx context.Context, ws *workspace, reusable bool) *installedSet {
	s := &installedSet{
		index:      make(map[string]int, len(ws.lock.Packages)),
		documents:  map[*doc.Object]parsedManifest{},
		candidates: map[*pkgmodel.LockedPackage]builtCandidate{},
		build: func(p *pkgmodel.LockedPackage) (*candidate, error) {
			return e.buildPinnedCandidate(ctx, ws, p)
		},
		reusable: reusable,
	}
	for i := range ws.lock.Packages {
		key := ref.Fold(install.LockedIdentity(&ws.lock.Packages[i]))
		if _, ok := s.index[key]; !ok {
			s.index[key] = i
		}
	}
	return s
}

// installedIndex is the index of the installed package of the identity, or -1.
func (ws *workspace) installedIndex(identity string) int {
	if i, ok := ws.installed.index[ref.Fold(identity)]; ok {
		return i
	}
	return -1
}

// installedPackage is the installed package of the identity, or nil.
func (ws *workspace) installedPackage(identity string) *pkgmodel.LockedPackage {
	if i := ws.installedIndex(identity); i >= 0 {
		return &ws.lock.Packages[i]
	}
	return nil
}

// manifest is the parsed package file of a record, parsed once.
func (ws *workspace) manifest(m any) (*pkgmodel.Document, error) {
	o, ok := m.(*doc.Object)
	if !ok {
		return pkgfile.Parse(m)
	}
	parsed, ok := ws.installed.documents[o]
	if !ok {
		parsed.doc, parsed.err = pkgfile.Parse(o)
		ws.installed.documents[o] = parsed
	}
	return parsed.doc, parsed.err
}

// entry is lockedEntry with the package file parsed once.
func (ws *workspace) entry(p *pkgmodel.LockedPackage) (*pkgmodel.Entry, error) {
	d, err := ws.manifest(p.Manifest)
	return selectLockedEntry(p, ws.env, d, err)
}

// candidate is pinnedCandidate, built once.
func (ws *workspace) candidate(p *pkgmodel.LockedPackage) (*candidate, error) {
	b, ok := ws.installed.candidates[p]
	if !ok {
		b.c, b.err = ws.installed.build(p)
		ws.installed.candidates[p] = b
	}
	return b.c, b.err
}

// #region Local satisfaction (protocol/lip-workspace.7.scd, "Installed packages")

// localDependency is the installed package that satisfies the dependency
// (source, rng) locally, or nil.
func (ws *workspace) localDependency(source graph.Ref, rng graph.Constraint) *candidate {
	byIdentity := ws.installed.byIdentity
	if !(ws.installed.reusable || byIdentity) || !source.Spec || source.Pinned {
		return nil
	}
	fits := func(variant string) *candidate {
		p := ws.installedPackage(ref.Identity(source.Target, variant))
		if p == nil {
			return nil
		}
		c, err := ws.candidate(p)
		if err != nil || (rng != nil && !rng.Contains(c.version)) {
			return nil
		}
		if !byIdentity && (c.source.Kind != ref.KindSpec || !ref.NamesEqual(c.source.Target, source.Target) ||
			c.source.Variant != variant) {
			return nil
		}
		if ws.unfitForChosenGame(c) {
			return nil
		}
		return c
	}
	if source.Compat != "" {
		return ws.localRoleDependency(source, fits) // compat_legacy_variants.go
	}
	return fits(source.Variant)
}

// localFor is graph.Problem.Local over the installed packages that take part
// in one solve.
func (ws *workspace) localFor(members ...[]graph.Candidate) func(graph.Ref, graph.Constraint) graph.Candidate {
	if !(ws.installed.reusable || ws.installed.byIdentity) || len(ws.lock.Packages) == 0 {
		return nil
	}
	in := map[string]graph.Candidate{}
	for _, list := range members {
		for _, c := range list {
			in[ref.Fold(c.Identity())] = c
		}
	}
	ws.installed.inSolve = in // compat_legacy_variants.go
	return func(source graph.Ref, rng graph.Constraint) graph.Candidate {
		c := ws.localDependency(source, rng)
		if c == nil {
			return nil
		}
		if m, ok := in[ref.Fold(c.Identity())]; ok {
			return m
		}
		return nil
	}
}

// unfitForChosenGame reports whether the operation chooses a game that does
// not satisfy the game dependencies of the installed package c.
func (ws *workspace) unfitForChosenGame(c *candidate) bool {
	return ws.installed.checkGame && ws.resolver.gameProblem(c.entry) != ""
}

// localRequest is the installed package that satisfies a request of an
// install or an update locally, as resolved for the request; nil when none
// does.
func (ws *workspace) localRequest(source ref.Ref, update bool) *candidate {
	if !ws.installed.reusable {
		return nil
	}
	if !update {
		if source.Kind != ref.KindSpec || source.GitRef == nil || source.GitRef.Kind != ref.GitRefVersion ||
			pkgmodel.IsInternalID(source.Target) {
			return nil
		}
		p := ws.installedPackage(ref.Identity(source.Target, source.Variant))
		if p == nil || p.Explicit {
			return nil
		}
		c, err := ws.candidate(p)
		if err != nil || c.source.Kind != ref.KindSpec || !ref.NamesEqual(c.source.Target, source.Target) ||
			c.source.Variant != source.Variant {
			return nil
		}
		v, err := semver.ParseStrict(source.GitRef.Name)
		if err != nil || !v.Equal(c.version) || (c.source.GitRef != nil && *c.source.GitRef != *source.GitRef) {
			return nil
		}
		if ws.unfitForChosenGame(c) {
			return nil
		}
		return c.withSource(ws.resolver, source)
	}
	switch {
	case source.Kind == ref.KindFile:
		path, err := source.LocalPath()
		if err != nil || !belowLocalStore(ws.root, path) {
			return nil
		}
		if info, err := os.Stat(path); err != nil || !info.Mode().IsRegular() {
			return nil
		}
	case source.Kind == ref.KindSpec && source.GitRef != nil && source.GitRef.Kind == ref.GitRefRev:
	default:
		return nil
	}
	for i := range ws.lock.Packages {
		p := &ws.lock.Packages[i]
		recorded, _, ok := ref.TryParse(p.Ref, true)
		if !ok || recorded.Kind != source.Kind || recorded.Variant != source.Variant {
			continue
		}
		if source.Kind == ref.KindFile {
			if recorded.Target != source.Target {
				continue
			}
		} else if !ref.NamesEqual(recorded.Target, source.Target) || recorded.GitRef == nil ||
			*recorded.GitRef != *source.GitRef || !strings.EqualFold(p.Commit, source.GitRef.Name) {
			continue
		}
		c, err := ws.candidate(p)
		if err != nil {
			return nil
		}
		return c.withSource(ws.resolver, source)
	}
	return nil
}

// belowLocalStore reports whether the absolute path is below <root>/.lip/local.
func belowLocalStore(root, path string) bool {
	dir := filepath.Join(root, filepath.FromSlash(pkgfile.LocalDir)) + string(filepath.Separator)
	path = filepath.Clean(path)
	if runtime.GOOS == "windows" {
		dir, path = strings.ToLower(dir), strings.ToLower(path)
	}
	return strings.HasPrefix(path, dir)
}

// #endregion

// #region Uninstalling from the state file

// recordedDep is a dependency that the state file records.
type recordedDep struct {
	source ref.Ref
	rng    semver.VersionRange
}

func recordedDeps(entry *pkgmodel.Entry) []recordedDep {
	var out []recordedDep
	for _, d := range entry.Deps {
		if isGameKey(d.Key) {
			continue
		}
		source, err := ref.Parse(pkgmodel.ExpandBare(d.Key), false)
		if err != nil {
			continue
		}
		rng, err := semver.ParseVersionRange(d.Range)
		if err != nil {
			continue
		}
		out = append(out, recordedDep{source, rng})
	}
	return out
}

// satisfier is the index of the installed package of the identity whose
// version satisfies rng, or -1.
func (ws *workspace) satisfier(identity string, rng semver.VersionRange) int {
	i := ws.installedIndex(identity)
	if i < 0 {
		return -1
	}
	v, err := semver.ParseStrict(install.LockedVersion(&ws.lock.Packages[i]))
	if err != nil || !rng.Contains(v) {
		return -1
	}
	return i
}

// recordedUninstall decides an uninstall from the state file alone
// (protocol/lip-workspace.7.scd, "Operations"): the packages reachable from the
// remaining explicitly installed ones over recorded dependencies stay, as
// recorded and in their order. ok is false when a dependency so reached has
// no installed package that satisfies it.
func (e *Engine) recordedUninstall(ws *workspace, op operation, targets map[int]bool) (cs changeSet, ok bool, err error) {
	packages := ws.lock.Packages
	kept := make([]bool, len(packages))
	var pending []int
	for i := range packages {
		if packages[i].Explicit && !targets[i] {
			kept[i] = true
			pending = append(pending, i)
		}
	}
	for len(pending) > 0 {
		i := pending[len(pending)-1]
		pending = pending[:len(pending)-1]
		c, err := ws.candidate(&packages[i])
		if err != nil {
			return changeSet{}, false, err
		}
		for _, d := range recordedDeps(c.entry) {
			j := ws.satisfier(ref.Identity(d.source.Target, d.source.Variant), d.rng)
			if ws.resolver.compat && isRoleVariant(d.source.Variant) { // compat_legacy_variants.go
				j = ws.roleSatisfier(&packages[i], d, j)
			}
			if j < 0 {
				return changeSet{}, false, nil
			}
			if !kept[j] {
				kept[j] = true
				pending = append(pending, j)
			}
		}
	}
	demoted := map[string]bool{}
	for i := range packages {
		if kept[i] && targets[i] {
			identity := install.LockedIdentity(&packages[i])
			demoted[ref.Fold(identity)] = true
			e.info(fmt.Sprintf("Package '%s' is still required by other packages; keeping it as a dependency.",
				identity))
		}
	}
	for i := len(packages) - 1; i >= 0; i-- {
		if !kept[i] {
			cs.changes = append(cs.changes, change{kind: uninstallChange, origin: i})
		}
	}
	if len(demoted) > 0 {
		cs.finish = func(remaining []pkgmodel.LockedPackage) []pkgmodel.LockedPackage {
			for i := range remaining {
				p := &remaining[i]
				if demoted[ref.Fold(install.LockedIdentity(p))] {
					e.reportMark(op, p, false)
					p.Explicit = false
				}
			}
			return remaining
		}
	}
	return cs, true, nil
}

// matchByIdentity makes the resolution of an uninstall that the state file
// alone cannot decide still match dependencies to the installed packages by
// identity (protocol/lip-workspace.7.scd, "Operations").
func (ws *workspace) matchByIdentity() {
	ws.installed.byIdentity = true
	ws.resolver.localDeps = make(map[string]semver.Version, len(ws.lock.Packages))
	for i := range ws.lock.Packages {
		p := &ws.lock.Packages[i]
		c, err := ws.candidate(p)
		if err != nil {
			continue
		}
		ws.resolver.localDeps[ref.Fold(c.Identity())] = c.version
		ws.matchRoleDependencies(p, c) // compat_legacy_variants.go
	}
}

func (e *Engine) reportMark(op operation, p *pkgmodel.LockedPackage, explicit bool) {
	verb := "Marking"
	if op.dryRun {
		verb = "Dry run: would mark"
	}
	state := "not explicitly installed."
	if explicit {
		state = "explicitly installed."
	}
	e.info(fmt.Sprintf("%s package '%s' version %s as %s", verb, install.LockedIdentity(p),
		install.LockedVersion(p), state))
}

// #endregion

// removedOverrides are the overrides of the packages that an operation
// uninstalls without replacing them (protocol/lip-workspace.7.scd, "Installing
// and uninstalling").
type removedOverrides struct {
	gone  map[string]bool // folded identities
	below map[overrideLink]pkgmodel.FileOverride
}

type overrideLink struct{ owner, path string }

// newRemovedOverrides indexes the overrides that the removed packages of
// installed record; gone holds their folded identities.
func newRemovedOverrides(installed []pkgmodel.LockedPackage, gone map[string]bool) *removedOverrides {
	r := &removedOverrides{gone: gone}
	if len(gone) == 0 {
		return r
	}
	for i := range installed {
		p := &installed[i]
		if len(p.Overrides) == 0 {
			continue
		}
		key := ref.Fold(install.LockedIdentity(p))
		if !gone[key] {
			continue
		}
		if r.below == nil {
			r.below = map[overrideLink]pkgmodel.FileOverride{}
		}
		for _, o := range p.Overrides {
			r.below[overrideLink{key, install.OverrideKey(o.Path)}] = o
		}
	}
	return r
}

// resolve is what is left of an override once the removed packages are gone:
// the override itself, or that of the same file which the removed owners
// below it recorded, of the first owner that stays. ok is false when no such
// owner stays.
func (r *removedOverrides) resolve(o pkgmodel.FileOverride) (_ pkgmodel.FileOverride, ok bool) {
	owner := ref.Fold(o.Owner)
	if !r.gone[owner] {
		return o, true
	}
	if r.below == nil {
		return o, false
	}
	path := install.OverrideKey(o.Path)
	// A chain has at most one link per removed package; more is a cycle.
	for range len(r.gone) {
		next, found := r.below[overrideLink{owner, path}]
		if !found {
			break
		}
		if owner = ref.Fold(next.Owner); !r.gone[owner] {
			next.Path = o.Path
			return next, true
		}
	}
	return o, false
}

// apply drops the overrides of removed owners, or takes over the overrides
// that those owners recorded. It leaves the slices of the records unchanged.
func (r *removedOverrides) apply(packages []pkgmodel.LockedPackage) {
	if len(r.gone) == 0 {
		return
	}
	for i := range packages {
		p := &packages[i]
		var left []pkgmodel.FileOverride
		changed := false
		for j, o := range p.Overrides {
			if !r.gone[ref.Fold(o.Owner)] {
				if changed {
					left = append(left, o)
				}
				continue
			}
			if !changed {
				changed = true
				left = append(left, p.Overrides[:j]...)
			}
			if kept, ok := r.resolve(o); ok {
				left = append(left, kept)
			}
		}
		if changed {
			p.Overrides = left
		}
	}
}

package engine

// Role variants of client workspaces (protocol/lip-workspace.7.scd, "Workspaces
// of the client" and its "Role variants"; protocol/state.json.5.scd, "The origin
// of a package file").
//
// With Profile.LegacyRoleVariants off (the default, and always on server
// workspaces) none of it applies and the engine follows the rest of the
// protocol only. An application that installs into client workspaces
// published with tooth.json role variants turns it on.
//
// Old releases are read from a tooth.json, where LiteLDev packages keep the
// server build in the label "" and the client build in "client" (or
// "client_<y>" next to "<y>"); mods published with a tooth.json depend on
// "X#client". Packages of LiteLDev and MiracleForest released with a
// lip.toml have no role variants: their client build is an entry of the
// variant "" (or "<y>"). On a client workspace, with the option on:
//
//   - R1 (rule 1 of "Role variants"): a dependency of a package read from a
//     tooth.json (installed or a candidate) on "X#client" ("X#client_<y>")
//     is looked up as "X" ("X#<y>") in every release of X read from a
//     lip.toml. A release of X read from a tooth.json is taken literally (its
//     "client" label), with no fallback either way. The candidate then has
//     the identity "X", and its recorded source is "X", so it unifies with
//     the bare "X" other packages depend on.
//   - Nothing else is rewritten. A dependency written in a lip.toml, and a
//     request, are literal: a lip.toml on a package released with a
//     tooth.json writes "X#client" itself, and a bare "X" gets the label "".
//   - One build (rule 2): a tooth.json "X#client" and a lip.toml "X" are two
//     builds of one package, so the solver never adds one next to the other
//     (candidate.ClashKey, graph's clashKeyer); it backtracks to another
//     version instead. Two such packages installed already stay. A failure
//     to solve because of it alone matches ErrRoleBuildClash.
//   - In place (rule 3): a request whose candidate is a lip.toml "X"
//     ("X#<y>") replaces an installed tooth.json "X#client"
//     ("X#client_<y>"), and a request whose candidate is a tooth.json
//     "X#client" replaces an installed lip.toml "X" (roleRecordsReplacedBy):
//     install (also with --no-dependencies) and update unpin it and drop it
//     from the explicit packages, so the plan uninstalls it unless something
//     still needs it.
//   - An installed "X#client" read from a lip.toml (a real client variant),
//     or one whose archive cannot be read, is never replaced; a request
//     for it whose release has no client variant fails as without the layer,
//     but without the switch signal, with a note to uninstall it and install "X".
//   - Plan: a dry run returning the planned packages, with which an
//     application can check a request before it runs it.
//   - Typed failures, so that an application can choose the identity to
//     request: a request "X#client" whose releases are all read from a
//     lip.toml without that variant fails with
//     errClientVariantNotInPackageToml (errClientVariantNotInToothJSON for a
//     tooth.json without that label); a request "X" over an installed
//     lip.toml "X" whose candidate is a tooth.json release with a client
//     label fails with errClientBuildInRoleVariant (checkClientBuild), as
//     it would install that release's "" (usually its server build).
//
// Which installed packages were read from a tooth.json (recordOrigin, rule
// 4): every package file the layer records carries markerKey, the member
// x-levilauncher-read-from of state.json(5), naming the file it was read
// from (package files ignore unknown keys). A record written without the
// layer is a lip.toml when its package file is not shaped like
// compat.Derive's output or it is a content package; otherwise its archive
// (the recorded commit, or its local source) is read only when a decision
// depends on the answer: for R1 (when the solver meets a dependency of the
// record on a role variant, or in an uninstall when two installed packages
// could satisfy it), for a replacement or checkClientBuild, and for ClashKey
// (only when a candidate that may be the other build is checked against
// it). What a read finds is marked in the state file the operation writes.
// A record whose archive cannot be read is taken literally, as without the
// layer: no R1, no ClashKey, no replacement, with a warning. Only the
// installation order of --no-dependencies guesses: an unread record counts
// as a lip.toml there.
//
// It can go once no published tooth.json package needs a client build of a
// package released with a lip.toml. To remove it from the SDK:
//  1. Delete this file and compat_legacy_variants_test.go.
//  2. In this package, undo every line marked "compat_legacy_variants.go"
//     (search for it):
//     - engine.go: delete Profile.LegacyRoleVariants and the res.compat line
//       of openWorkspace; Install passes unpinned and
//       explicitIdentities(ws.lock) to makePlan again; Install, Update and
//       installWithoutDependencies lose replacedRoles (and Update the
//       second test of its "not installed" check); requestedCandidates
//       loses checkClientBuild; firstCandidate loses missingRole;
//       pinnedCandidate passes no fromTooth and sets no installed or
//       origin; inInstallationOrder and lockedOrderNode take env again
//       (inInstallationOrder(remaining, ws.env), lockedOrderNode(p,
//       ws.env)); orderNode loses fromTooth and installationOrder the
//       stripped test; Engine loses onPlan, and execute its call.
//     - installed.go: delete the lines marked so.
//     - errors.go: Error loses compatKind.
//     - resolver.go: candidate loses compat, fromTooth, installed and
//       origin, walk loses toothDependent and failures (and report its
//       count), resolver loses compat and origins; newCandidate loses
//       fromTooth and uses r.graphRef(dep); ResolveLazy returns
//       r.resolve(...); resolveArchive loses the stripRole and
//       noteMissingRole lines and records pf.Raw.
//     - doc.go: the sentence on this layer.
//  3. In package graph: delete Ref.Compat, resolveKey.compat,
//     clashKeyer, clashHinter, ErrBuildClash, clashKeyOf, isInstalled, clashBlocker and
//     its call in blocker, packageIDOf, noteClashFailure and its call in
//     recordFailure, reportsClash, search.clashReasons and clashFailures,
//     and ResolutionError.buildClash and Is.
//  4. Applications drop Profile.LegacyRoleVariants, the dry run (Plan) and
//     their handling of errClientVariantNotInPackageToml,
//     errClientVariantNotInToothJSON, errClientBuildInRoleVariant and
//     ErrRoleBuildClash.
//
// WARNING: removing the layer breaks workspaces where R1 satisfied a
// tooth.json mod's "X#client" with a lip.toml "X": the engine then needs
// "X#client" again, which no lip.toml release has, so every operation on
// such a workspace fails to solve. Before removing it, make sure no such
// mod is in use (its author moved it to a lip.toml depending on bare "X"),
// or have the application tell users to update or uninstall those mods.
// State files stay readable: the marker is an unknown key, and the records
// name the variant installed.

import (
	"errors"
	"fmt"
	"slices"
	"strings"
	"sync"

	"github.com/LiteLDev/lip/sdk/go/internal/compat"
	"github.com/LiteLDev/lip/sdk/go/internal/doc"
	"github.com/LiteLDev/lip/sdk/go/internal/graph"
	"github.com/LiteLDev/lip/sdk/go/internal/install"
	"github.com/LiteLDev/lip/sdk/go/internal/liperr"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/internal/ref"
)

// roleVariantName is the role variant of the default variant.
const roleVariantName = "client"

// markerKey is the key of a recorded package file naming the file the
// package was read from (compat.ToothFileName or pkgmodel.PackageFileName):
// protocol/state.json.5.scd, "The origin of a package file". Its name is kept
// for the state files already written.
const markerKey = "x-levilauncher-read-from"

// compatToothDependent is graph.Ref.Compat of a dependency, on a role
// variant, of a package read from a tooth.json: R1 applies to it.
const compatToothDependent = "tooth.json"

// errClientVariantNotInPackageToml matches (errors.Is), with the layer on, the
// ErrNoPackageFound of a request for a role variant ("X#client",
// "X#client_<y>") when every release looked at is read from a lip.toml
// without an entry of that variant for the environment: the release keeps
// the client build in "X" ("X#<y>").
var errClientVariantNotInPackageToml = errors.New("engine: the lip.toml release has no client variant")

var errClientVariantNotInToothJSON = errors.New("engine: the tooth.json release has no client label")

var errClientBuildInRoleVariant = errors.New("engine: the tooth.json release keeps its client build in a client variant")

var errRoleBuildClash = graph.ErrBuildClash

// legacyVariantsOn reports whether the layer applies to an environment.
func (e *Engine) legacyVariantsOn(env environment) bool {
	return e.host.Profile.LegacyRoleVariants && env.Side == pkgmodel.SideClient
}

// isRoleVariant reports whether a variant is "client" or "client_<y>".
func isRoleVariant(variant string) bool { return roleCanonical(variant) != variant }

// roleCanonical is the variant R1 looks up for a role variant: "client" ->
// "", "client_<y>" -> "<y>" (a valid variant name); any other variant is
// itself.
func roleCanonical(variant string) string {
	if variant == roleVariantName {
		return ""
	}
	if rest, ok := strings.CutPrefix(variant, roleVariantName+"_"); ok && ref.IsValidVariant(rest) {
		return rest
	}
	return variant
}

// roleOf is the role variant of a variant: "" -> "client", "<y>" ->
// "client_<y>".
func roleOf(variant string) string {
	if variant == "" {
		return roleVariantName
	}
	return roleVariantName + "_" + variant
}

// #region Resolving (R1)

// dependencyRef is a dependency of a package as the solver sees it: one on
// a role variant, of a package read from a tooth.json, is marked for R1.
func (r *resolver) dependencyRef(dep ref.Ref, fromTooth bool) graph.Ref {
	g := r.graphRef(dep)
	if fromTooth && isRoleVariant(dep.Variant) {
		g.Compat = compatToothDependent
	}
	return g
}

// stripRole is the source a candidate is resolved for in a release (d): for
// a dependency R1 applies to, in a release read from a lip.toml, the source
// with the role stripped; otherwise the source.
func (r *resolver) stripRole(w *walk, d *packageDocument, source ref.Ref) ref.Ref {
	if !w.toothDependent || d.isLegacy() || !isRoleVariant(source.Variant) {
		return source
	}
	stripped, err := source.WithVariant(roleCanonical(source.Variant))
	if err != nil {
		return source
	}
	return stripped
}

// recordedManifest is the package file the state file records for a
// candidate: with the layer, a copy carrying markerKey.
func (r *resolver) recordedManifest(d *packageDocument, pf *pkgmodel.Document) any {
	if !r.compat {
		return pf.Raw
	}
	o, ok := pf.Raw.(*doc.Object)
	if !ok {
		return pf.Raw
	}
	m := o.Clone()
	m.Set(markerKey, d.fileName())
	return m
}

// roleFailures counts, for one walk, the reports and those that are a
// release without an entry of the role variant asked for, by file.
type roleFailures struct{ reports, packageToml, toothJSON int }

// noteMissingRole counts a release (d, read as pf) without an entry of the
// variant asked for, when that is a role variant the release has no
// variant of at all (not one without an entry for this side or platform).
func (r *resolver) noteMissingRole(w *walk, d *packageDocument, pf *pkgmodel.Document, variant string) {
	if !r.compat || !isRoleVariant(variant) {
		return
	}
	for _, v := range pf.Variants {
		if v.Name == variant {
			return
		}
	}
	if d.isLegacy() {
		w.failures.toothJSON++
	} else {
		w.failures.packageToml++
	}
}

// missingRoleKind is the compatKind of firstCandidate's ErrNoPackageFound
// for a request (source) whose walk found nothing: one of the sentinels
// when every report was a release without the role variant asked for, of
// one file; otherwise nil. A request for an installed "X#client" read from
// a lip.toml (a package with a real client variant, such as a third-party
// one) gets no sentinel, as nothing replaces such a record, but a note
// (appended to the message) on what to do instead.
func (ws *workspace) missingRoleKind(w *walk, source ref.Ref) (error, string) {
	f := w.failures
	if !ws.resolver.compat || !isRoleVariant(source.Variant) || f.reports == 0 {
		return nil, ""
	}
	var kind error
	switch f.reports {
	case f.packageToml:
		kind = errClientVariantNotInPackageToml
	case f.toothJSON:
		kind = errClientVariantNotInToothJSON
	default:
		return nil, ""
	}
	// An application switches to "X" on the lip.toml sentinel, which replaces
	// an installed "X#client" only when it was read from a tooth.json.
	identity := ref.Identity(source.Target, source.Variant)
	p := ws.installedPackage(identity)
	if kind != errClientVariantNotInPackageToml || p == nil {
		return kind, ""
	}
	why := ""
	switch ws.readOrigin(p) {
	case originTooth:
		return kind, ""
	case originPackageToml:
		why = "is read from a lip.toml"
	default:
		why = "cannot be told to be read from a tooth.json (its archive cannot be read)"
	}
	canonical := ref.Identity(source.Target, roleCanonical(source.Variant))
	return nil, fmt.Sprintf("\nThe installed '%s' %s, so %s does not replace it with '%s'. To move"+
		" to that release, uninstall '%s' and install '%s'.", install.LockedIdentity(p), why, "lip",
		canonical, install.LockedIdentity(p), canonical)
}

// #endregion

// #region One build (graph's clashKeyer)

// ClashKey is the package of a tooth.json client build ("X" for a role
// variant "X#client" read from a tooth.json) or of a lip.toml package
// without a role variant (its identity), folded; otherwise "", as always
// without the layer and for a record whose origin cannot be read.
func (c *candidate) ClashKey() string {
	if !c.compat {
		return ""
	}
	fromTooth := c.fromTooth
	if c.origin != nil {
		switch c.origin.get() {
		case originTooth:
			fromTooth = true
		case originPackageToml:
			fromTooth = false
		default:
			return ""
		}
	}
	switch role := isRoleVariant(c.variant); {
	case fromTooth && role:
		return ref.Fold(ref.Identity(c.id, roleCanonical(c.variant)))
	case !fromTooth && !role:
		return ref.Fold(c.Identity())
	}
	return ""
}

// MayClash reports, without reading an origin, whether c and other may be
// two builds of one package: one of a role variant, the other of the
// variant it stands for, and neither known to be of the wrong origin.
func (c *candidate) MayClash(other graph.Candidate) bool {
	o, ok := other.(*candidate)
	if !ok || !c.compat || !o.compat {
		return false
	}
	role, plain := c, o
	if !isRoleVariant(c.variant) {
		role, plain = o, c
	}
	if !isRoleVariant(role.variant) || isRoleVariant(plain.variant) || roleCanonical(role.variant) != plain.variant {
		return false
	}
	return role.mayBe(originTooth) && plain.mayBe(originPackageToml)
}

// mayBe reports whether the candidate is, or may be, of the origin.
func (c *candidate) mayBe(want recordOrigin) bool {
	o := originPackageToml
	if c.fromTooth {
		o = originTooth
	}
	if c.origin != nil {
		o = c.origin.known()
	}
	return o == originUnknown || o == want
}

// Installed reports whether the candidate is an installed package (from
// the state file).
func (c *candidate) Installed() bool { return c.installed }

// #endregion

// #region Installed packages

// recordOrigin is the file an installed package was read from.
type recordOrigin int

const (
	originUnknown     recordOrigin = iota // not read yet
	originPackageToml                     // a lip.toml
	originTooth                           // a tooth.json
	originUnreadable                      // its archive cannot be read: taken literally
)

// lazyOrigin is a recordOrigin read when first needed, shared by the copies
// of a candidate.
type lazyOrigin struct {
	once sync.Once
	read func() recordOrigin
	peek func() recordOrigin
	v    recordOrigin
	// toothDeps are the dependencies as R1 reads them, when the origin was
	// unknown at first and the candidate depends on a role variant.
	toothDeps []graph.Dependency
	// marked is the manifest with the origin read, once read.
	marked any
}

// recorded is the manifest to record for the candidate.
func (c *candidate) recorded() any {
	if c.origin != nil && c.origin.marked != nil {
		return c.origin.marked
	}
	return c.manifest
}

func (l *lazyOrigin) get() recordOrigin {
	l.once.Do(func() { l.v = l.read() })
	return l.v
}

// known is the origin without reading it.
func (l *lazyOrigin) known() recordOrigin {
	if l.peek == nil {
		return l.v
	}
	return l.peek()
}

// knownOrigin is the origin of a record known without reading its archive:
// its markerKey, an earlier read, or the shape of its package file (not
// shaped like compat.Derive's output: a lip.toml); originUnknown otherwise.
func (ws *workspace) knownOrigin(p *pkgmodel.LockedPackage) recordOrigin {
	r := ws.resolver
	o, ok := p.Manifest.(*doc.Object)
	if !r.compat || !ok {
		return originPackageToml
	}
	if v, ok := o.Get(markerKey); ok {
		if s, _ := v.(string); s == compat.ToothFileName {
			return originTooth
		}
		return originPackageToml
	}
	if v, ok := r.origins.Load(o); ok {
		return v.(recordOrigin)
	}
	if pkgmodel.IsInternalID(stringMember(o, "id")) {
		return originPackageToml // content packages are read from a package file
	}
	if source, _, ok := ref.TryParse(p.Ref, true); ok && source.Kind == ref.KindFile {
		if path, err := source.LocalPath(); err == nil && belowLocalStore(ws.root, path) {
			return originPackageToml
		}
	}
	if pf, err := ws.manifest(o); err != nil || !shapedDerived(o, pf, ws.env) {
		return originPackageToml
	}
	return originUnknown
}

// readOrigin is the origin of a record, reading its archive when it is not
// known; what it reads is marked on the record.
func (ws *workspace) readOrigin(p *pkgmodel.LockedPackage) recordOrigin {
	if o := ws.knownOrigin(p); o != originUnknown {
		return o
	}
	r := ws.resolver
	key := p.Manifest.(*doc.Object)
	origin := originUnreadable
	if d := ws.readRecordArchive(p); d != nil {
		origin = originPackageToml
		if d.isLegacy() {
			origin = originTooth
		}
		m := key.Clone()
		m.Set(markerKey, d.fileName())
		p.Manifest = m
		if parsed, ok := ws.installed.documents[key]; ok {
			ws.installed.documents[m] = parsed
		}
	} else if r.warnOnce("origin " + install.LockedIdentity(p)) {
		r.onWarning(fmt.Sprintf("Cannot tell whether the installed package '%s' version %s was read from a"+
			" tooth.json: its archive cannot be read. %s takes it as written.",
			install.LockedIdentity(p), install.LockedVersion(p), "lip"))
	}
	r.origins.Store(key, origin)
	return origin
}

// pinnedOrigin is the fromTooth of a record's candidate and its origin,
// read only when a decision depends on it.
func (ws *workspace) pinnedOrigin(p *pkgmodel.LockedPackage) (bool, *lazyOrigin) {
	if !ws.resolver.compat {
		return false, nil
	}
	if o := ws.knownOrigin(p); o != originUnknown {
		l := &lazyOrigin{v: o}
		l.once.Do(func() {})
		return o == originTooth, l
	}
	l := &lazyOrigin{peek: func() recordOrigin { return ws.knownOrigin(p) }}
	l.read = func() recordOrigin {
		o := ws.readOrigin(p)
		if o != originUnreadable {
			l.marked = p.Manifest
		}
		return o
	}
	return false, l
}

// lazyDependencies are the dependencies of an installed candidate whose
// origin was unknown: read as R1 does when it turns out to be a tooth.json.
// The origin is read when the solver first meets these dependencies.
func (c *candidate) lazyDependencies() []graph.Dependency {
	l := c.origin
	if l.toothDeps == nil {
		return c.deps
	}
	if l.get() == originTooth {
		return l.toothDeps
	}
	return c.deps
}

// prepareLazyDependencies lets the dependencies of an installed candidate of
// unknown origin wait for that origin.
func (ws *workspace) prepareLazyDependencies(c *candidate) {
	if c.origin == nil || c.origin.peek == nil {
		return
	}
	for _, d := range c.deps {
		if isRoleVariant(d.Source.Variant) {
			c.origin.toothDeps = ws.resolver.dependencies(c.entry, true)
			return
		}
	}
}

// localRoleDependency is localDependency for a dependency R1 applies to.
func (ws *workspace) localRoleDependency(source graph.Ref, fits func(string) *candidate) *candidate {
	inSolve := func(variant string) *candidate {
		c := fits(variant)
		if c == nil {
			return nil
		}
		if _, ok := ws.installed.inSolve[ref.Fold(c.Identity())]; !ok {
			return nil
		}
		return c
	}
	literal := inSolve(source.Variant)
	stripped := inSolve(roleCanonical(source.Variant))
	if literal != nil && literal.mayBe(originTooth) && literal.origin != nil && literal.origin.get() == originTooth {
		return literal
	}
	if stripped != nil && stripped.mayBe(originPackageToml) && stripped.origin != nil &&
		stripped.origin.get() == originPackageToml {
		return stripped
	}
	return nil
}

// roleSatisfier is the index of the installed package that satisfies a
// recorded dependency on a role variant in an uninstall, or -1; literal is
// that of the role variant itself. Origins are read only when the choice
// depends on them.
func (ws *workspace) roleSatisfier(p *pkgmodel.LockedPackage, d recordedDep, literal int) int {
	stripped := ws.satisfier(ref.Identity(d.source.Target, roleCanonical(d.source.Variant)), d.rng)
	if literal < 0 && stripped < 0 {
		return -1
	}
	owner := ws.knownOrigin(p)
	if owner == originPackageToml || owner == originUnreadable {
		return literal
	}
	may := func(i int, want recordOrigin) bool {
		if i < 0 {
			return false
		}
		o := ws.knownOrigin(&ws.lock.Packages[i])
		return o == originUnknown || o == want
	}
	asLiteral, asStripped := may(literal, originTooth), may(stripped, originPackageToml)
	switch {
	case stripped < 0 && asLiteral:
		return literal // the only one, whichever file either was read from
	case literal < 0 && asStripped:
		return stripped
	case !asLiteral && !asStripped:
		if owner == originUnknown && literal >= 0 && ws.readOrigin(p) != originTooth {
			return literal
		}
		return -1
	}
	if ws.readOrigin(p) != originTooth {
		return literal
	}
	if asStripped && ws.readOrigin(&ws.lock.Packages[stripped]) == originPackageToml {
		return stripped
	}
	if asLiteral && ws.readOrigin(&ws.lock.Packages[literal]) == originTooth {
		return literal
	}
	return -1
}

// matchRoleDependencies makes each dependency on a role variant of the
// installed candidate c name the installed package that roleSatisfier chooses
// for it, so that an uninstall that resolves matches it alike.
func (ws *workspace) matchRoleDependencies(p *pkgmodel.LockedPackage, c *candidate) {
	if !ws.resolver.compat {
		return
	}
	deps := recordedDeps(c.entry)
	if len(deps) != len(c.deps) || !slices.ContainsFunc(deps, func(d recordedDep) bool {
		return isRoleVariant(d.source.Variant)
	}) {
		return
	}
	matched := slices.Clone(c.deps)
	for i, d := range deps {
		if !isRoleVariant(d.source.Variant) {
			continue
		}
		j := ws.roleSatisfier(p, d, ws.satisfier(ref.Identity(d.source.Target, d.source.Variant), d.rng))
		if j < 0 {
			// The resolver reads it as the origin of the record says.
			matched[i] = c.Dependencies()[i]
			continue
		}
		if chosen, err := d.source.WithVariant(ws.lock.Packages[j].Variant); err == nil {
			matched[i].Source = ws.resolver.graphRef(chosen)
		}
	}
	c.deps = matched
	if c.origin != nil {
		c.origin.toothDeps = nil
	}
}

// orderFromTooth is orderNode.fromTooth of a record, as known (an unread
// record counts as a lip.toml).
func (ws *workspace) orderFromTooth(p *pkgmodel.LockedPackage) bool {
	return ws.resolver.compat && ws.knownOrigin(p) == originTooth
}

// readOrderOrigins reads the origins of the records whose dependency on a
// role variant R1 could satisfy with another node, so that the order may
// depend on them.
func (ws *workspace) readOrderOrigins(nodes []orderNode) {
	if !ws.resolver.compat {
		return
	}
	index := make(map[string]int, len(nodes))
	for i := range nodes {
		index[ref.Fold(nodes[i].identity)] = i
	}
	find := func(identity string, d recordedDep) int {
		i, ok := index[ref.Fold(identity)]
		if !ok || nodes[i].version == nil || !d.rng.Contains(*nodes[i].version) {
			return -1
		}
		return i
	}
	for i := range nodes {
		n := &nodes[i]
		if n.fromTooth || n.locked == nil || ws.knownOrigin(n.locked) != originUnknown {
			continue
		}
		for _, d := range recordedDeps(&pkgmodel.Entry{Deps: n.dependencies}) {
			if !isRoleVariant(d.source.Variant) {
				continue
			}
			j := find(ref.Identity(d.source.Target, roleCanonical(d.source.Variant)), d)
			if j >= 0 && !nodes[j].fromTooth {
				n.fromTooth = ws.readOrigin(n.locked) == originTooth
				break
			}
		}
	}
}

// readRecordArchive reads the package document of the archive a record was
// installed from (its recorded commit, or its local source), or nil.
func (ws *workspace) readRecordArchive(p *pkgmodel.LockedPackage) *packageDocument {
	r := ws.resolver
	source, err := parseRecordedSource(p)
	if err != nil {
		return nil
	}
	var h *archiveHandle
	if source.Kind == ref.KindSpec {
		if p.Commit == "" {
			return nil
		}
		h, err = ws.provider.OpenCommit(r.ctx, source.Target, p.Commit)
	} else {
		plain, perr := source.WithVariant("")
		if perr != nil {
			return nil
		}
		h, err = ws.provider.Open(r.ctx, plain)
	}
	if err != nil {
		return nil
	}
	d, err := r.documents.doCtx(r.ctx, h.Key, func() (*packageDocument, error) { return readArchive(h) })
	if err != nil || !ref.NamesEqual(d.id(), stringMember(p.Manifest, "id")) {
		return nil
	}
	return d
}

// shapedDerived reports whether a package file has only what compat.Derive
// writes for the environment: no other top-level keys, and one entry per
// variant, for the environment, without an asset of type "mcmod".
func shapedDerived(o *doc.Object, pf *pkgmodel.Document, env environment) bool {
	for _, k := range o.Keys() {
		switch k {
		case pkgmodel.FormatKey, "id", "version", "info", "variants":
		default:
			return false
		}
	}
	for _, v := range pf.Variants {
		if len(v.Entries) != 1 {
			return false
		}
		e := &v.Entries[0]
		if e.Side != env.Side || !strings.EqualFold(e.Platform, env.Platform) || e.McmodAsset() >= 0 {
			return false
		}
	}
	return true
}

// roleRecordsReplacedBy are the identities of the installed packages that
// requested candidates replace in place, for a candidate whose identity is
// not installed: for a lip.toml "X" ("X#<y>"), an installed "X#client"
// ("X#client_<y>") read from a tooth.json; for a tooth.json "X#client"
// ("X#client_<y>"), an installed "X" ("X#<y>") read from a lip.toml.
func (ws *workspace) roleRecordsReplacedBy(candidates []*candidate) []string {
	if !ws.resolver.compat {
		return nil
	}
	var out []string
	for _, c := range candidates {
		if ws.installedPackage(c.Identity()) != nil {
			continue
		}
		var other string
		want := originTooth
		switch role := isRoleVariant(c.variant); {
		case !c.fromTooth && !role:
			other = roleOf(c.variant)
		case c.fromTooth && role:
			other, want = roleCanonical(c.variant), originPackageToml
		default:
			continue
		}
		if !ref.IsValidVariant(other) && other != "" {
			continue
		}
		p := ws.installedPackage(ref.Identity(c.id, other))
		if p == nil || ws.readOrigin(p) != want {
			continue
		}
		if identity := install.LockedIdentity(p); !containsIdentity(out, identity) {
			out = append(out, identity)
		}
	}
	return out
}

// checkClientBuild fails a request whose candidate (c), read from a
// tooth.json, has the identity of an installed lip.toml package ("X") while
// the release keeps its client build in "X#client" ("X#client_<y>"): it
// would install the release's "X" (usually its server build) in place of
// the client build. An application then requests "X#client".
func (ws *workspace) checkClientBuild(r request, c *candidate) error {
	if !ws.resolver.compat || !c.fromTooth || isRoleVariant(c.variant) {
		return nil
	}
	role := roleOf(c.variant)
	p := ws.installedPackage(c.Identity())
	if !ref.IsValidVariant(role) || p == nil {
		return nil
	}
	pf, err := pkgfile.Parse(c.manifest)
	if err != nil || pf.SelectEntry(role, ws.env.Side, ws.env.Platform) == nil ||
		ws.readOrigin(p) != originPackageToml {
		return nil
	}
	return &engineError{Msg: fmt.Sprintf("Cannot use '%s': %s %s is read from a tooth.json, which keeps its client"+
		" build in '%s', while the installed '%s' is read from a lip.toml. Request '%s' instead.", r.arg,
		c.Identity(), c.version, ref.Identity(c.id, role), install.LockedIdentity(p), ref.Identity(c.id, role)),
		compatKind: errClientBuildInRoleVariant, Code: liperr.CodeInvalidArgument}
}

// withoutIdentities is list without the identities of remove.
func withoutIdentities(list, remove []string) []string {
	if len(remove) == 0 {
		return list
	}
	var out []string
	for _, id := range list {
		if !containsIdentity(remove, id) {
			out = append(out, id)
		}
	}
	return out
}

// #endregion

// #region Installation order

// strippedIdentity is the identity R1 may satisfy a dependency of the node
// with ("X" for "X#client" of a package read from a tooth.json), or "".
func (n orderNode) strippedIdentity(source ref.Ref) string {
	if !n.fromTooth || !isRoleVariant(source.Variant) {
		return ""
	}
	return ref.Identity(source.Target, roleCanonical(source.Variant))
}

// isStripped reports whether the node is a package of a strippedIdentity
// (one not read from a tooth.json).
func (n orderNode) isStripped(identity string) bool {
	return identity != "" && !n.fromTooth
}

// #endregion

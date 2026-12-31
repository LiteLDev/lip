package graph

import (
	"context"
	"crypto/sha1"
	"encoding/hex"
	"errors"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/semver"
)

// Fake candidates and resolvers for the solver tests.

// parseRef reads the refs of the tests: a URL, or a remote repository
// "<target>[#variant][@gitref]".
func parseRef(text string) Ref {
	if strings.HasPrefix(text, "https://") {
		return Ref{Text: text, Target: text}
	}
	r := Ref{Text: text, Spec: true}
	target := text
	if at := strings.Index(target, "@"); at >= 0 {
		r.Pinned = true
		target = target[:at]
	}
	if hash := strings.Index(target, "#"); hash >= 0 {
		r.Variant = target[hash+1:]
		target = target[:hash]
	}
	r.Target = target
	return r
}

type fakeCandidate struct {
	id, variant string
	version     semver.Version
	source      Ref
	archiveKey  string
	commit      string
	deps        []Dependency
	clash       string
}

func (c *fakeCandidate) Identity() string {
	if c.variant == "" {
		return c.id
	}
	return c.id + "#" + c.variant
}
func (c *fakeCandidate) Version() semver.Version    { return c.version }
func (c *fakeCandidate) Variant() string            { return c.variant }
func (c *fakeCandidate) Commit() string             { return c.commit }
func (c *fakeCandidate) ArchiveKey() string         { return c.archiveKey }
func (c *fakeCandidate) Source() Ref                { return c.source }
func (c *fakeCandidate) Dependencies() []Dependency { return c.deps }
func (c *fakeCandidate) ClashKey() string           { return Fold(c.clash) }
func (c *fakeCandidate) Installed() bool            { return false }

type pkgOpts struct {
	source  string
	variant string
	deps    []Dependency
	clash   string // a ClashKey, which clashes whatever the identities
}

// pkg is TestCandidates.Make.
func pkg(id, version string, o pkgOpts) *fakeCandidate {
	source := o.source
	if source == "" {
		source = id
		if o.variant != "" {
			source += "#" + o.variant
		}
	}
	ref := parseRef(source)
	key := ref.Text + "@" + version
	sum := sha1.Sum([]byte(Fold(key)))
	c := &fakeCandidate{
		id: id, variant: o.variant, version: semver.MustParse(version), source: ref,
		archiveKey: key, commit: hex.EncodeToString(sum[:]), deps: o.deps,
		clash: o.clash,
	}
	return c
}

func dep(source string, rng string) Dependency {
	return Dependency{Source: parseRef(source), Range: mustRange(rng)}
}

func mustRange(s string) Range {
	r, err := semver.ParseRange(s)
	if err != nil {
		panic(err)
	}
	return Range{r}
}

func request(source string) Request { return Request{Source: parseRef(source)} }

type resolveCall struct {
	ref string
	rng string
}

// fakeResolver maps a source, as written, to its candidates in order, and
// filters them by range like the real resolver.
type fakeResolver struct {
	candidates map[string][]Candidate
	calls      []resolveCall
	produced   int
}

func newResolver() *fakeResolver { return &fakeResolver{candidates: map[string][]Candidate{}} }

func (r *fakeResolver) add(c *fakeCandidate) {
	r.candidates[c.source.Text] = append(r.candidates[c.source.Text], c)
}

func (r *fakeResolver) addVersions(spec string, versions ...string) {
	for _, v := range versions {
		r.add(pkg(spec, v, pkgOpts{}))
	}
}

type countingSequence struct {
	r     *fakeResolver
	items []Candidate
	rng   Constraint
}

func (s *countingSequence) Next(context.Context) (Candidate, bool, error) {
	for len(s.items) > 0 {
		c := s.items[0]
		s.items = s.items[1:]
		if s.rng == nil || s.rng.Contains(c.Version()) {
			s.r.produced++
			return c, true, nil
		}
	}
	return nil, false, nil
}

func (r *fakeResolver) ResolveLazy(_ context.Context, source Ref, rng Constraint, _ func(Diagnostic)) Sequence {
	call := resolveCall{ref: source.Text}
	if rng != nil {
		call.rng = rng.String()
	}
	r.calls = append(r.calls, call)
	return &countingSequence{r: r, items: r.candidates[source.Text], rng: rng}
}

func names(cs []Candidate) []string {
	out := make([]string, len(cs))
	for i, c := range cs {
		out[i] = c.Identity() + "@" + c.Version().String()
	}
	return out
}

func solve(t *testing.T, r Resolver, requests []Request, pinned ...Candidate) *Solution {
	t.Helper()
	s, err := Solve(context.Background(), Problem{Requests: requests, Pinned: pinned, Resolver: r})
	if err != nil {
		t.Fatal(err)
	}
	return s
}

func solveFails(t *testing.T, r Resolver, requests []Request, pinned ...Candidate) string {
	t.Helper()
	_, err := Solve(context.Background(), Problem{Requests: requests, Pinned: pinned, Resolver: r})
	var re *ResolutionError
	if !errors.As(err, &re) {
		t.Fatalf("want ResolutionError, got %v", err)
	}
	return re.Message
}

func equal(t *testing.T, want, got []string) {
	t.Helper()
	if strings.Join(want, "|") != strings.Join(got, "|") {
		t.Fatalf("want %v\ngot  %v", want, got)
	}
}

package catalog

import (
	"context"
	"encoding/json"
	"slices"

	"github.com/LiteLDev/lip/sdk/go/versions"
)

// The versions of the game of a side and a platform, which one rule gives
// for the server and the client (versions.ParseGame): the server's from the
// builds list (https://levimc.org/api/v5/mc/bds/versions/index.json,
// prot/lip-package.7.scd, "The server"), the client's from the lists of
// versions of the client (mc/gdk and mc/android, prot/lip-catalog.7.scd,
// "Versions of the client"). They are the versions of the virtual
// dependency on the game (ids.MinecraftID); the SDK reads no repository for
// them.

// mcKindBDS is the file of the builds list, below Client.MCBaseURL.
const mcKindBDS = "bds"

// serverMembers maps the platforms of the server to the member of the
// builds list that holds their builds.
var serverMembers = map[string]string{
	"win-x64":   "server/win-x64",
	"linux-x64": "server/linux-x64",
}

// GameBuild is a version of the package of the game and the build it is of.
type GameBuild struct {
	// Version is the version: a release a.b.c or a patch a.b.c-patch.d.
	Version string `json:"version"`
	// Build is the build of it that the list names first (for the client
	// of Windows, "release" is read before "preview").
	Build string `json:"build"`
	// Preview is whether every build of it is a preview (a build of the
	// client in "preview", or for Android a "beta"); always false for the
	// server.
	Preview bool `json:"preview,omitempty"`
}

// gameKind is the file the versions of the game of side and platform are
// read from ("bds", "gdk" or "android") and the member of it read, "" for
// one without versions of the game. Sides and platforms are compared ASCII
// case-insensitively.
func gameKind(side, platform string) (kind, member string) {
	switch asciiLower(side) {
	case SideServer:
		if m, ok := serverMembers[asciiLower(platform)]; ok {
			return mcKindBDS, m
		}
	case SideClient:
		return clientVersionsKind(platform)
	}
	return "", ""
}

// GameVersionsURL is the URL of the file the versions of the game of side
// and platform are read from (DefaultMCBaseURL), "" when there is none.
func GameVersionsURL(side, platform string) string {
	kind, _ := gameKind(side, platform)
	if kind == "" {
		return ""
	}
	return (&Client{}).mcURL(kind)
}

// gameBuildOf is a build of a list and whether it is a preview.
type gameBuildOf struct {
	build   string
	preview bool
}

// gameBuilds are the builds of side and platform in doc, in the order of
// the file: for the server, the strings of the member of the platform; for
// the client, the versions of the client of the platform, previews
// included.
func gameBuilds(kind, member string, doc []byte) []gameBuildOf {
	var out []gameBuildOf
	switch kind {
	case mcKindBDS:
		for _, raw := range arrayMember(objectMembers(doc)[member]) {
			var s *string
			if json.Unmarshal(raw, &s) == nil && s != nil {
				out = append(out, gameBuildOf{build: *s})
			}
		}
	case mcKindGDK:
		g := ParseGDKVersions(doc)
		for _, v := range g.Release {
			out = append(out, gameBuildOf{build: v.Version})
		}
		for _, v := range g.Preview {
			out = append(out, gameBuildOf{build: v.Version, preview: true})
		}
	case mcKindAndroid:
		for _, v := range ParseAndroidVersions(doc)[member] {
			out = append(out, gameBuildOf{build: v.Version, preview: v.Beta})
		}
	}
	return out
}

// ParseGameVersions is the versions of the game of side and platform read
// from doc, the file that GameVersionsURL names: each build of the list
// that is a build (versions.ParseGame) is a build of its release and of its
// patch; anything else is left out. Each version is listed once, with the
// first build of it, from the highest version to the lowest (SemVer
// precedence). The server of "win-x64" and "linux-x64" reads the members
// "server/win-x64" and "server/linux-x64" of the builds list; the client
// reads the versions of the client of its platform (ParseClientVersions).
// Any other side or platform has none.
func ParseGameVersions(side, platform string, doc []byte) []GameBuild {
	kind, member := gameKind(side, platform)
	out := []GameBuild{}
	if kind == "" {
		return out
	}
	byVersion := map[string]*GameBuild{}
	var order []string
	for _, b := range gameBuilds(kind, member, doc) {
		g, ok := versions.ParseGame(b.build)
		if !ok {
			continue
		}
		for _, v := range g.Versions() {
			if c := byVersion[v]; c != nil {
				c.Preview = c.Preview && b.preview
				continue
			}
			byVersion[v] = &GameBuild{Version: v, Build: b.build, Preview: b.preview}
			order = append(order, v)
		}
	}
	for _, v := range order {
		out = append(out, *byVersion[v])
	}
	slices.SortStableFunc(out, func(a, b GameBuild) int { return versions.Compare(b.Version, a.Version) })
	return out
}

// GameVersions fetches the versions of the game of side and platform
// (ParseGameVersions). A side or platform without them has none, and
// nothing is fetched. A failure is ErrIndexUnavailable, or the context's
// error.
func (c *Client) GameVersions(ctx context.Context, side, platform string) ([]GameBuild, error) {
	kind, _ := gameKind(side, platform)
	if kind == "" {
		return []GameBuild{}, nil
	}
	body, _, _, err := c.fetchDocument(ctx, c.mcURL(kind), Validator{})
	if err != nil {
		return nil, err
	}
	return ParseGameVersions(side, platform, body), nil
}

// GameVersions is Client.GameVersions read as Load reads the catalogue:
// from the cache while fresh, else asked for again; with stale set (and the
// error) when only the cached copy could be read.
func (s *Source) GameVersions(ctx context.Context, side, platform string, refresh bool) (builds []GameBuild, stale bool, err error) {
	kind, _ := gameKind(side, platform)
	if kind == "" {
		return []GameBuild{}, false, nil
	}
	client := s.Client
	if client == nil {
		client = NewClient()
	}
	body, stale, err := s.document(ctx, client.mcURL(kind), refresh)
	if body == nil {
		return nil, false, err
	}
	return ParseGameVersions(side, platform, body), stale, err
}

package catalog

import (
	"context"
	"encoding/json"
	"strings"
)

// The versions of the client (protocol/lip-catalog.md, "Versions of the
// client"): the versions of Minecraft a launcher can set up on a platform,
// from levimc.org's lists of versions of the game for Windows (GDK) and for
// Android. A launcher needs no other list of versions of the game.

// Files of the lists of versions of the client, below Client.MCBaseURL.
const (
	mcKindGDK     = "gdk"
	mcKindAndroid = "android"
)

// GDKVersion is an entry of the list of versions of the client for Windows:
// a version of the game (four numbers, the fourth written with two digits,
// such as "1.26.70.03") and what a launcher installs it from. Members other
// than version are not defined by the protocol; they are read as given,
// their zero value when missing or not of their type.
type GDKVersion struct {
	Version string `json:"version"`
	// URLs are the addresses of the package (.msixvc) of the version.
	URLs []string `json:"urls,omitempty"`
	// Timestamp is when levimc.org first listed it, in Unix seconds.
	Timestamp int64 `json:"timestamp,omitempty"`
	// MD5 is the MD5 of the package, in lower-case hexadecimal.
	MD5 string `json:"md5,omitempty"`
}

// GDKVersions is https://levimc.org/api/v5/mc/gdk/versions/index.json: the
// versions of the game for Windows, release and preview, each newest first.
type GDKVersions struct {
	Release []GDKVersion `json:"release"`
	Preview []GDKVersion `json:"preview"`
}

// AndroidVersion is an entry of the list of versions of the client for
// Android: a version of the game (three or four numbers, the fourth
// without leading zeros, such as "1.26.70.3"), its version code, and
// whether it is a beta (exactly true).
type AndroidVersion struct {
	Code    int64  `json:"code"`
	Version string `json:"version"`
	Beta    bool   `json:"beta"`
}

// AndroidVersions is https://levimc.org/api/v5/mc/android/versions/index.json:
// the versions of the game for Android by ABI ("arm64-v8a"), each newest
// first.
type AndroidVersions map[string][]AndroidVersion

// ClientVersion is a version of the client of a platform: the version of the
// game as its file writes it, and whether it is a preview.
type ClientVersion struct {
	Version string `json:"version"`
	Preview bool   `json:"preview"`
}

// androidABIs maps the platforms of Android to the member of the list of
// versions for Android they read.
var androidABIs = map[string]string{
	"android-arm64": "arm64-v8a",
	"android-arm":   "armeabi-v7a",
	"android-x64":   "x86_64",
	"android-x86":   "x86",
}

// clientVersionsKind is the file the versions of the client of platform are
// read from ("gdk" or "android"), and for Android the member read; kind is
// "" for a platform without versions of the client. Platforms are compared
// ASCII case-insensitively.
func clientVersionsKind(platform string) (kind, abi string) {
	p := asciiLower(platform)
	if p == "win-x64" {
		return mcKindGDK, ""
	}
	if abi, ok := androidABIs[p]; ok {
		return mcKindAndroid, abi
	}
	return "", ""
}

// objectMembers is a JSON object's members; nil when it is not an object.
func objectMembers(raw []byte) map[string]json.RawMessage {
	var m map[string]json.RawMessage
	if json.Unmarshal(raw, &m) != nil {
		return nil
	}
	return m
}

// arrayMember is a member that is an array; nil when it is missing or of
// another type.
func arrayMember(raw json.RawMessage) []json.RawMessage {
	var list []json.RawMessage
	if raw == nil || json.Unmarshal(raw, &list) != nil {
		return nil
	}
	return list
}

// versionEntry is the members of an entry of a list of versions whose
// version is a string; ok is false for an entry that is not an object or
// whose version is not a string.
func versionEntry(raw json.RawMessage) (members map[string]json.RawMessage, version string, ok bool) {
	members = objectMembers(raw)
	var v *string
	if members == nil || json.Unmarshal(members["version"], &v) != nil || v == nil {
		return nil, "", false
	}
	return members, *v, true
}

// ParseGDKVersions reads the list of versions for Windows as
// protocol/lip-catalog.md, "Versions of the client", reads it: "release" and
// "preview" when they are arrays, of objects whose "version" is a string;
// anything else is left out. A document that is not a JSON object has none.
func ParseGDKVersions(doc []byte) *GDKVersions {
	out := &GDKVersions{Release: []GDKVersion{}, Preview: []GDKVersion{}}
	members := objectMembers(doc)
	read := func(raw json.RawMessage) []GDKVersion {
		list := []GDKVersion{}
		for _, e := range arrayMember(raw) {
			m, version, ok := versionEntry(e)
			if !ok {
				continue
			}
			v := GDKVersion{Version: version, URLs: stringsMember(m["urls"])}
			_ = json.Unmarshal(m["timestamp"], &v.Timestamp)
			_ = json.Unmarshal(m["md5"], &v.MD5)
			list = append(list, v)
		}
		return list
	}
	out.Release = read(members["release"])
	out.Preview = read(members["preview"])
	return out
}

// ParseAndroidVersions reads the list of versions for Android as
// protocol/lip-catalog.md, "Versions of the client", reads it: each member
// that is an array, of objects whose "version" is a string; anything else is
// left out. beta is true only when it is exactly true. A document that is not
// a JSON object has none.
func ParseAndroidVersions(doc []byte) AndroidVersions {
	out := AndroidVersions{}
	for abi, raw := range objectMembers(doc) {
		list := arrayMember(raw)
		if list == nil {
			continue
		}
		entries := []AndroidVersion{}
		for _, e := range list {
			m, version, ok := versionEntry(e)
			if !ok {
				continue
			}
			v := AndroidVersion{Version: version}
			_ = json.Unmarshal(m["code"], &v.Code)
			_ = json.Unmarshal(m["beta"], &v.Beta)
			entries = append(entries, v)
		}
		out[abi] = entries
	}
	return out
}

// appendClientVersion adds a version of the client unless it is not a game
// of an instance (IsGame) or is equal to one before it (GamesEqual).
func appendClientVersion(out []ClientVersion, version string, preview bool) []ClientVersion {
	if !IsGame(version) {
		return out
	}
	for _, v := range out {
		if GamesEqual(v.Version, version) {
			return out
		}
	}
	return append(out, ClientVersion{Version: version, Preview: preview})
}

// ClientVersions are the versions of the client for Windows: those of
// Release, then those of Preview (previews), in their order, leaving out
// versions that are not games of an instance and versions equal to one
// before them.
func (g *GDKVersions) ClientVersions() []ClientVersion {
	out := []ClientVersion{}
	if g == nil {
		return out
	}
	for _, v := range g.Release {
		out = appendClientVersion(out, v.Version, false)
	}
	for _, v := range g.Preview {
		out = appendClientVersion(out, v.Version, true)
	}
	return out
}

// ClientVersions are the versions of the client of an ABI ("arm64-v8a"):
// those of a's member for it in their order, a beta a preview, leaving out
// versions that are not games of an instance and versions equal to one
// before them.
func (a AndroidVersions) ClientVersions(abi string) []ClientVersion {
	out := []ClientVersion{}
	for _, v := range a[abi] {
		out = appendClientVersion(out, v.Version, v.Beta)
	}
	return out
}

// ParseClientVersions is the versions of the client of platform read from
// doc, the file of levimc.org that platform reads (ClientVersionsURL): the
// list for Windows for "win-x64", the list for Android for "android-arm64",
// "android-arm", "android-x64" and "android-x86" (the members "arm64-v8a",
// "armeabi-v7a", "x86_64" and "x86"); platforms compared ASCII
// case-insensitively. Any other platform has none.
func ParseClientVersions(platform string, doc []byte) []ClientVersion {
	switch kind, abi := clientVersionsKind(platform); kind {
	case mcKindGDK:
		return ParseGDKVersions(doc).ClientVersions()
	case mcKindAndroid:
		return ParseAndroidVersions(doc).ClientVersions(abi)
	}
	return []ClientVersion{}
}

// ClientVersionsURL is the URL of the file the versions of the client of
// platform are read from (DefaultMCBaseURL), "" for a platform without
// versions of the client.
func ClientVersionsURL(platform string) string {
	kind, _ := clientVersionsKind(platform)
	if kind == "" {
		return ""
	}
	return (&Client{}).mcURL(kind)
}

// SetupGames are the versions of the game a launcher can set up for an
// instance (protocol/lip-catalog.md, "Setting up an instance"): the
// versions of the client of its platform that are not previews, in their
// order. They are the games of GameSetupTarget.
func SetupGames(versions []ClientVersion) []string {
	out := []string{}
	for _, v := range versions {
		if !v.Preview {
			out = append(out, v.Version)
		}
	}
	return out
}

// CanSetUp is the available of SetupTarget for the versions of the client of
// an instance's platform: a game of the loader list can be set up when it
// is equal to one of them that is not a preview (SetupGames).
func CanSetUp(versions []ClientVersion) func(game string) bool {
	games := SetupGames(versions)
	return func(game string) bool {
		for _, g := range games {
			if GamesEqual(g, strings.TrimSpace(game)) {
				return true
			}
		}
		return false
	}
}

// FetchGDKVersions fetches the list of versions of the client for Windows
// (DefaultMCBaseURL + "gdk/versions/index.json"). A failure is
// ErrIndexUnavailable, or the context's error.
func (c *Client) FetchGDKVersions(ctx context.Context) (*GDKVersions, error) {
	body, _, _, err := c.fetchDocument(ctx, c.mcURL(mcKindGDK), Validator{})
	if err != nil {
		return nil, err
	}
	return ParseGDKVersions(body), nil
}

// FetchAndroidVersions fetches the list of versions of the client for
// Android (DefaultMCBaseURL + "android/versions/index.json"). A failure is
// ErrIndexUnavailable, or the context's error.
func (c *Client) FetchAndroidVersions(ctx context.Context) (AndroidVersions, error) {
	body, _, _, err := c.fetchDocument(ctx, c.mcURL(mcKindAndroid), Validator{})
	if err != nil {
		return nil, err
	}
	return ParseAndroidVersions(body), nil
}

// FetchClientVersions fetches the versions of the client of platform
// (ParseClientVersions). A platform without versions of the client has
// none, and nothing is fetched. A failure means the file cannot be read:
// the platform has no versions then.
func (c *Client) FetchClientVersions(ctx context.Context, platform string) ([]ClientVersion, error) {
	kind, _ := clientVersionsKind(platform)
	if kind == "" {
		return []ClientVersion{}, nil
	}
	body, _, _, err := c.fetchDocument(ctx, c.mcURL(kind), Validator{})
	if err != nil {
		return nil, err
	}
	return ParseClientVersions(platform, body), nil
}

// ClientVersions is FetchClientVersions read as Load reads the catalogue:
// from the cache while fresh, else asked for again; with stale set (and the
// error) when only the cached copy could be read.
func (s *Source) ClientVersions(ctx context.Context, platform string, refresh bool) (versions []ClientVersion, stale bool, err error) {
	body, stale, err := s.mcDocument(ctx, platform, refresh)
	if body == nil {
		if err == nil {
			return []ClientVersion{}, false, nil
		}
		return nil, false, err
	}
	return ParseClientVersions(platform, body), stale, err
}

// GDKVersions is FetchGDKVersions read as Load reads the catalogue.
func (s *Source) GDKVersions(ctx context.Context, refresh bool) (versions *GDKVersions, stale bool, err error) {
	body, stale, err := s.mcDocument(ctx, "win-x64", refresh)
	if body == nil {
		return nil, false, err
	}
	return ParseGDKVersions(body), stale, err
}

// AndroidVersions is FetchAndroidVersions read as Load reads the catalogue.
func (s *Source) AndroidVersions(ctx context.Context, refresh bool) (versions AndroidVersions, stale bool, err error) {
	body, stale, err := s.mcDocument(ctx, "android-arm64", refresh)
	if body == nil {
		return nil, false, err
	}
	return ParseAndroidVersions(body), stale, err
}

// mcDocument is the list of versions of the client that platform reads,
// through the cache (document); nil without error for a platform without
// one.
func (s *Source) mcDocument(ctx context.Context, platform string, refresh bool) (json.RawMessage, bool, error) {
	kind, _ := clientVersionsKind(platform)
	if kind == "" {
		return nil, false, nil
	}
	client := s.Client
	if client == nil {
		client = NewClient()
	}
	return s.document(ctx, client.mcURL(kind), refresh)
}

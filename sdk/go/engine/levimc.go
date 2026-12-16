package engine

import (
	"context"
	"encoding/json"
	"fmt"
	"io"
	"net/http"
	"slices"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
	"github.com/LiteLDev/lip/sdk/go/semver"
)

// The lists that the engine reads from levimc.org: the versions of the
// packages of LiteLDev (the files of the catalogue, prot/lip-catalog.7.scd,
// "Files"), which are never learned from the tags of their repositories,
// and the builds of the game (game.go).

// levimcAPI is the base of the API of levimc.org.
const levimcAPI = "https://levimc.org/api/v5/"

// isLiteLDev reports whether a package id is one of LiteLDev
// (github.com/LiteLDev/<name>), compared ASCII case-insensitively: its
// versions come from the catalogue of levimc.org only.
func isLiteLDev(spec string) bool {
	return len(spec) > len(pkgmodel.BarePrefix) && strings.EqualFold(spec[:len(pkgmodel.BarePrefix)], pkgmodel.BarePrefix) &&
		!strings.Contains(spec[len(pkgmodel.BarePrefix):], "/")
}

// levimcClient reads the API of levimc.org with the engine's HTTP client.
type levimcClient struct {
	client *http.Client
	lists  memo[[]specVersion]
}

// errNotListed is a document that levimc.org does not have (404).
type errNotListed struct{ url string }

func (e *errNotListed) Error() string { return e.url + " does not exist" }

// get reads a document of the API, path relative to levimcAPI.
func (c *levimcClient) get(ctx context.Context, path string) ([]byte, error) {
	url := levimcAPI + path
	req, err := http.NewRequestWithContext(ctx, http.MethodGet, url, nil)
	if err != nil {
		return nil, err
	}
	resp, err := c.client.Do(req)
	if err != nil {
		if ctxErr := ctx.Err(); ctxErr != nil {
			return nil, ctxErr
		}
		return nil, unavailablef(err, "Could not read %s.", url)
	}
	defer resp.Body.Close()
	if resp.StatusCode == http.StatusNotFound {
		return nil, &errNotListed{url: url}
	}
	if resp.StatusCode != http.StatusOK {
		return nil, unavailablef(nil, "Could not read %s: the server answered %s.", url, resp.Status)
	}
	body, err := io.ReadAll(resp.Body)
	if err != nil {
		if ctxErr := ctx.Err(); ctxErr != nil {
			return nil, ctxErr
		}
		return nil, unavailablef(err, "Could not read %s.", url)
	}
	return body, nil
}

// versions are the versions of a package of LiteLDev: the strings
// versions[].version of https://levimc.org/api/v5/mods/<id>/index.json that
// are versions, highest precedence first, each with its tag "v" + version.
// A package that the catalogue has no file for has no versions.
func (c *levimcClient) versions(ctx context.Context, spec string) ([]specVersion, error) {
	return c.lists.do(strings.ToLower(spec), func() ([]specVersion, error) {
		body, err := c.get(ctx, "mods/"+spec+"/index.json")
		if _, ok := err.(*errNotListed); ok {
			// The file is named by the id as the catalogue writes it:
			// look up its spelling in index.json.
			listed, lerr := c.listedID(ctx, spec)
			if lerr != nil || listed == "" || listed == spec {
				return []specVersion{}, lerr
			}
			body, err = c.get(ctx, "mods/"+listed+"/index.json")
			if _, ok := err.(*errNotListed); ok {
				return []specVersion{}, nil
			}
		}
		if err != nil {
			return nil, err
		}
		var file struct {
			Versions []json.RawMessage `json:"versions"`
		}
		if json.Unmarshal(body, &file) != nil {
			return nil, unavailablef(nil, "The catalogue file of %s (%smods/%s/index.json) is not a JSON object"+
				" with \"versions\".", spec, levimcAPI, spec)
		}
		var out []specVersion
		seen := map[string]bool{}
		for _, raw := range file.Versions {
			var entry struct {
				Version *string `json:"version"`
			}
			if json.Unmarshal(raw, &entry) != nil || entry.Version == nil {
				continue
			}
			v, err := semver.ParseStrict(*entry.Version)
			if err != nil || seen[*entry.Version] {
				continue
			}
			seen[*entry.Version] = true
			out = append(out, specVersion{Version: v, Tag: "v" + *entry.Version})
		}
		slices.SortStableFunc(out, func(a, b specVersion) int {
			return semver.CompareTagVersions(semver.TagVersion{Version: a.Version, Tag: a.Tag},
				semver.TagVersion{Version: b.Version, Tag: b.Tag})
		})
		return out, nil
	})
}

// listedID is the id of index.json of the catalogue that is spec, compared
// ASCII case-insensitively; "" when it lists none.
func (c *levimcClient) listedID(ctx context.Context, spec string) (string, error) {
	body, err := c.get(ctx, "mods/index.json")
	if _, ok := err.(*errNotListed); ok {
		return "", nil
	}
	if err != nil {
		return "", err
	}
	var index struct {
		Mods []struct {
			ID *string `json:"id"`
		} `json:"mods"`
	}
	_ = json.Unmarshal(body, &index)
	for _, m := range index.Mods {
		if m.ID != nil && strings.EqualFold(*m.ID, spec) {
			return *m.ID, nil
		}
	}
	return "", nil
}

// gameBuilds are the builds of the game that can be installed in a
// workspace of side on platform, from the lists of levimc.org (lip-package(7),
// "The server"; lip-catalog(7), "Versions of the client"), as given: for
// the server the member "server/win-x64" or "server/linux-x64" of
// mc/bds/versions/index.json (buildHint "windows" or "linux" selects one,
// otherwise the platform does); for the client of Windows the "release" of
// mc/gdk/versions/index.json, and of Android the builds of its ABI of
// mc/android/versions/index.json that are no beta.
func (c *levimcClient) gameBuilds(ctx context.Context, side, platform, buildHint string) ([]string, error) {
	platform = strings.ToLower(platform)
	var builds []string
	if side == pkgmodel.SideServer {
		member := "server/win-x64"
		if strings.EqualFold(buildHint, "linux") || (buildHint == "" && strings.HasPrefix(platform, "linux")) {
			member = "server/linux-x64"
		}
		body, err := c.get(ctx, "mc/bds/versions/index.json")
		if err != nil {
			return nil, err
		}
		var list map[string]json.RawMessage
		if json.Unmarshal(body, &list) != nil {
			return nil, unavailablef(nil, "The builds list %smc/bds/versions/index.json is not a JSON object.",
				levimcAPI)
		}
		var raw []json.RawMessage
		_ = json.Unmarshal(list[member], &raw)
		for _, r := range raw {
			var b string
			if json.Unmarshal(r, &b) == nil {
				builds = append(builds, b)
			}
		}
		return builds, nil
	}
	if platform == "win-x64" {
		body, err := c.get(ctx, "mc/gdk/versions/index.json")
		if err != nil {
			return nil, err
		}
		var list struct {
			Release []struct {
				Version *string `json:"version"`
			} `json:"release"`
		}
		_ = json.Unmarshal(body, &list)
		for _, v := range list.Release {
			if v.Version != nil {
				builds = append(builds, *v.Version)
			}
		}
		return builds, nil
	}
	abi, ok := map[string]string{"android-arm64": "arm64-v8a", "android-arm": "armeabi-v7a",
		"android-x64": "x86_64", "android-x86": "x86"}[platform]
	if !ok {
		return nil, &Error{Msg: fmt.Sprintf("levimc.org lists no builds of the game for %s %s.", side, platform)}
	}
	body, err := c.get(ctx, "mc/android/versions/index.json")
	if err != nil {
		return nil, err
	}
	var list map[string][]struct {
		Version *string `json:"version"`
		Beta    bool    `json:"beta"`
	}
	_ = json.Unmarshal(body, &list)
	for _, v := range list[abi] {
		if v.Version != nil && !v.Beta {
			builds = append(builds, *v.Version)
		}
	}
	return builds, nil
}

// noCatalogueVersions is why a package of LiteLDev has no candidate when
// the catalogue lists no version of it.
const noCatalogueVersions = "the catalogue of levimc.org lists no version of it (" + levimcAPI +
	"mods/<id>/index.json), and the versions of the packages of LiteLDev come only from there; a branch, tag" +
	" or commit can be named with '@branch:<name>', '@tag:<name>' or '@rev:<commit>'"

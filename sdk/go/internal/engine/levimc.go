package engine

import (
	"context"
	"encoding/json"
	"fmt"
	"io"
	"net/http"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/internal/httpclient"
	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
)

// The lists of the builds of the game that the engine reads from levimc.org
// (game.go). Every package, those of LiteLDev included, takes its versions
// from its source.

// levimcAPI is the base of the API of levimc.org.
const levimcAPI = "https://levimc.org/api/v5/"

// levimcClient reads the API of levimc.org with the engine's HTTP client.
type levimcClient struct {
	client *http.Client
	// docs, when set, keeps the documents read in one call.
	docs *memo[[]byte]
}

// errNotListed is a document that levimc.org does not have (404).
type errNotListed struct{ url string }

func (e *errNotListed) Error() string { return e.url + " does not exist" }

// get reads a document of the API, path relative to levimcAPI.
func (c *levimcClient) get(ctx context.Context, path string) ([]byte, error) {
	if c.docs == nil {
		return c.fetch(ctx, path)
	}
	return c.docs.doCtx(ctx, path, func() ([]byte, error) { return c.fetch(ctx, path) })
}

func (c *levimcClient) fetch(ctx context.Context, path string) ([]byte, error) {
	url := levimcAPI + path
	req, err := http.NewRequestWithContext(ctx, http.MethodGet, url, nil)
	if err != nil {
		return nil, err
	}
	resp, err := httpclient.Do(c.client, req, nil)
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
		return nil, &engineError{Msg: fmt.Sprintf("levimc.org lists no builds of the game for %s %s.", side, platform)}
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

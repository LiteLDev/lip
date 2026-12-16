package config

import (
	"context"
	"errors"
	"fmt"
	"net/http"
	"net/url"
	"strings"
	"time"

	"github.com/LiteLDev/lip/sdk/go/githubproxy"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/httpclient"
)

// GithubProbeURL is the URL of the request of the reachability check of
// GitHub (prot/lip-tui.1.scd, "GitHub reachability").
const GithubProbeURL = "https://github.com/LiteLDev/lip.git/info/refs?service=git-upload-pack"

// GithubProbeTimeout is how long the reachability check waits for the
// headers of the response (prot/lip-tui.1.scd, "GitHub reachability").
const GithubProbeTimeout = 10 * time.Second

// RewriteGithubURL is the URL of a GitHub request sent through the GitHub
// proxy proxy (prot/config.toml.5.scd, "github_proxy"); false when no proxy
// applies: proxy is empty, the request is not a GitHub request, or the
// result is the request's own URL.
func RewriteGithubURL(proxy, rawURL string) (string, bool) {
	return githubproxy.Rewrite(proxy, rawURL)
}

// ProbeGithub is the reachability check of GitHub (prot/lip-tui.1.scd,
// "GitHub reachability"): an HTTPS GET of GithubProbeURL, following
// redirects, directly when proxy is "", otherwise through the GitHub proxy
// proxy, a URI as github_proxy is. It returns "" when the headers of a
// response of status 2xx arrive within GithubProbeTimeout, and otherwise why
// GitHub is not reached; the error is that of ctx when it is done first.
// client sends the request; nil is the default client of the SDK
// (httpclient.Default). Nothing of the response is read but its status.
func ProbeGithub(ctx context.Context, client *http.Client, proxy string) (string, error) {
	target := GithubProbeURL
	if proxy != "" {
		u, err := url.Parse(proxy)
		if err != nil || !u.IsAbs() || (!strings.EqualFold(u.Scheme, "http") && !strings.EqualFold(u.Scheme, "https")) {
			return fmt.Sprintf("'%s' is not an http:// or https:// URL.", proxy), nil
		}
		rewritten, ok := RewriteGithubURL(proxy, target)
		if !ok {
			// Never sent directly instead (prot/lip-tui.1.scd).
			return fmt.Sprintf("'%s' is not a GitHub proxy.", proxy), nil
		}
		target = rewritten
	}
	client = httpclient.WithRedirects(client)
	probeCtx, cancel := context.WithTimeout(ctx, GithubProbeTimeout)
	defer cancel()
	req, err := http.NewRequestWithContext(probeCtx, http.MethodGet, target, nil)
	if err != nil {
		return fmt.Sprintf("Could not connect to GitHub: %v", err), nil
	}
	req.Header.Set("User-Agent", host.UserAgent())
	resp, err := client.Do(req)
	if err != nil {
		if ctx.Err() != nil {
			return "", ctx.Err()
		}
		if errors.Is(probeCtx.Err(), context.DeadlineExceeded) {
			return fmt.Sprintf("No answer from GitHub within %g seconds.", GithubProbeTimeout.Seconds()), nil
		}
		var ue *url.Error
		if errors.As(err, &ue) {
			err = ue.Err
		}
		return fmt.Sprintf("Could not connect to GitHub: %v", err), nil
	}
	resp.Body.Close()
	if resp.StatusCode < 200 || resp.StatusCode > 299 {
		return fmt.Sprintf("GitHub answered with the HTTP status %d.", resp.StatusCode), nil
	}
	return "", nil
}

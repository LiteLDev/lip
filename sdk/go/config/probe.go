package config

import (
	"context"
	"net/http"
	"net/url"
	"strings"
	"time"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/githubproxy"
	"github.com/LiteLDev/lip/sdk/go/internal/hostenv"
	"github.com/LiteLDev/lip/sdk/go/internal/httpclient"
)

const (
	githubProbeURL     = "https://github.com/LiteLDev/lip.git/info/refs?service=git-upload-pack"
	githubProbeTimeout = 10 * time.Second
)

// Probe checks GitHub reachability through proxy using host's HTTP transport
// (protocol/lip-tui.1.scd, "GitHub reachability").
func Probe(ctx context.Context, proxy string, h host.Host) (bool, error) {
	if err := checkCtx(ctx); err != nil {
		return false, err
	}
	target := githubProbeURL
	if proxy != "" {
		u, err := url.Parse(proxy)
		if err != nil || !u.IsAbs() || (!strings.EqualFold(u.Scheme, "http") && !strings.EqualFold(u.Scheme, "https")) {
			return false, nil
		}
		rewritten, ok := githubproxy.Rewrite(proxy, target)
		if !ok {
			return false, nil
		}
		target = rewritten
	}
	client := httpclient.ForEnv(h.Environment)
	probeCtx, cancel := context.WithTimeout(ctx, githubProbeTimeout)
	defer cancel()
	req, err := http.NewRequestWithContext(probeCtx, http.MethodGet, target, nil)
	if err != nil {
		return false, nil
	}
	req.Header.Set("User-Agent", hostenv.UserAgent(h.Environment))
	resp, err := client.Do(req)
	if err != nil {
		if ctx != nil && ctx.Err() != nil {
			return false, &lip.Error{Code: lip.CodeTaskCancelled, Message: ctx.Err().Error(), Err: ctx.Err()}
		}
		return false, nil
	}
	resp.Body.Close()
	return resp.StatusCode >= 200 && resp.StatusCode <= 299, nil
}

package config

import (
	"context"
	"errors"
	"net/http"
	"strings"
	"testing"
	"time"
)

type probeTransport struct {
	urls   []string
	status int
	err    error
	wait   bool
}

func (p *probeTransport) RoundTrip(req *http.Request) (*http.Response, error) {
	p.urls = append(p.urls, req.URL.String())
	if p.wait {
		<-req.Context().Done()
		return nil, req.Context().Err()
	}
	if p.err != nil {
		return nil, p.err
	}
	return &http.Response{StatusCode: p.status, Body: http.NoBody, Request: req}, nil
}

func TestProbeGithub(t *testing.T) {
	ctx := context.Background()
	tr := &probeTransport{status: 200}
	c := &http.Client{Transport: tr}
	if why, err := ProbeGithub(ctx, c, ""); why != "" || err != nil {
		t.Fatalf("direct: %q, %v", why, err)
	}
	if why, err := ProbeGithub(ctx, c, "https://gh-proxy.org/"); why != "" || err != nil {
		t.Fatalf("proxy: %q, %v", why, err)
	}
	want := []string{GithubProbeURL, "https://gh-proxy.org/" + GithubProbeURL}
	if strings.Join(tr.urls, " ") != strings.Join(want, " ") {
		t.Fatalf("requests %q, want %q", tr.urls, want)
	}

	tr.status = 403
	if why, _ := ProbeGithub(ctx, c, ""); why != "GitHub answered with the HTTP status 403." {
		t.Fatalf("403: %q", why)
	}
	tr.err = errors.New("refused")
	if why, _ := ProbeGithub(ctx, c, ""); !strings.HasPrefix(why, "Could not connect to GitHub: ") {
		t.Fatalf("error: %q", why)
	}
	n := len(tr.urls)
	if why, _ := ProbeGithub(ctx, c, `C:\proxy`); !strings.Contains(why, "is not an http:// or https:// URL") || len(tr.urls) != n {
		t.Fatalf("invalid proxy: %q, requests %d", why, len(tr.urls)-n)
	}

	cancelled, cancel := context.WithCancel(ctx)
	cancel()
	if _, err := ProbeGithub(cancelled, &http.Client{Transport: &probeTransport{wait: true}}, ""); !errors.Is(err, context.Canceled) {
		t.Fatalf("cancelled: %v", err)
	}
	if GithubProbeTimeout != 10*time.Second {
		t.Fatalf("GithubProbeTimeout = %v", GithubProbeTimeout)
	}
}

func TestRewriteGithubURL(t *testing.T) {
	if got, ok := RewriteGithubURL(AutomaticGithubProxy, "https://github.com/a/b.git"); !ok ||
		got != "https://gh-proxy.org/https://github.com/a/b.git" {
		t.Fatalf("RewriteGithubURL = %q, %v", got, ok)
	}
	if _, ok := RewriteGithubURL("", "https://github.com/a/b.git"); ok {
		t.Fatal("RewriteGithubURL without a proxy")
	}
}

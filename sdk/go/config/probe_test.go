package config

import (
	"context"
	"errors"
	"net/http"
	"strings"
	"testing"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/internal/hosttest"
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

func TestProbe(t *testing.T) {
	ctx := context.Background()
	tr := &probeTransport{status: 200}
	h := host.Host{Environment: &hosttest.Env{RoundTripper: tr}}

	if ok, err := Probe(ctx, "", h); !ok || err != nil {
		t.Fatalf("direct: %v, %v", ok, err)
	}
	if ok, err := Probe(ctx, "https://gh-proxy.org/", h); !ok || err != nil {
		t.Fatalf("proxy: %v, %v", ok, err)
	}
	want := []string{githubProbeURL, "https://gh-proxy.org/" + githubProbeURL}
	if strings.Join(tr.urls, " ") != strings.Join(want, " ") {
		t.Fatalf("requests %q, want %q", tr.urls, want)
	}

	tr.status = 403
	if ok, err := Probe(ctx, "", h); ok || err != nil {
		t.Fatalf("403: %v, %v", ok, err)
	}
	tr.err = errors.New("refused")
	if ok, err := Probe(ctx, "", h); ok || err != nil {
		t.Fatalf("error: %v, %v", ok, err)
	}
	n := len(tr.urls)
	if ok, err := Probe(ctx, `C:\proxy`, h); ok || err != nil || len(tr.urls) != n {
		t.Fatalf("invalid proxy: %v, %v, requests %d", ok, err, len(tr.urls)-n)
	}

	cancelled, cancel := context.WithCancel(ctx)
	cancel()
	waitHost := host.Host{Environment: &hosttest.Env{RoundTripper: &probeTransport{wait: true}}}
	if _, err := Probe(cancelled, "", waitHost); lip.CodeOf(err) != lip.CodeTaskCancelled {
		t.Fatalf("cancelled code = %q", lip.CodeOf(err))
	}
}

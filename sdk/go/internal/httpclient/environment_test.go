package httpclient

import (
	"net/http"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/host"
	"github.com/LiteLDev/lip/sdk/go/internal/hostenv"
)

type recordingTransport struct{ ua string }

func (r *recordingTransport) RoundTrip(req *http.Request) (*http.Response, error) {
	r.ua = req.Header.Get("User-Agent")
	return &http.Response{StatusCode: 204, Body: http.NoBody, Request: req}, nil
}

func TestTransportIsTheEnvironments(t *testing.T) {
	rt := &recordingTransport{}
	c := ForEnv(host.Environment{Transport: rt, UserAgent: "LeviLauncher/1"})
	req, _ := http.NewRequest(http.MethodGet, "https://a.example/", nil)
	resp, err := c.Do(req)
	if err != nil {
		t.Fatal(err)
	}
	resp.Body.Close()
	if resp.StatusCode != 204 || rt.ua != "LeviLauncher/1" {
		t.Fatalf("status %d, User-Agent %q", resp.StatusCode, rt.ua)
	}
	c2 := ForEnv(host.Environment{Transport: rt})
	if resp, err = c2.Do(req); err != nil {
		t.Fatal(err)
	}
	resp.Body.Close()
	if rt.ua != hostenv.DefaultUserAgent {
		t.Fatalf("User-Agent without one of the Environment %q", rt.ua)
	}
}

func TestForEnvRefusesHTTPSToHTTPRedirect(t *testing.T) {
	c := ForEnv(host.Environment{Transport: &recordingTransport{}})
	next, _ := http.NewRequest(http.MethodGet, "http://example.com/repo.git/info/refs", nil)
	prev, _ := http.NewRequest(http.MethodGet, "https://example.com/repo.git/info/refs", nil)
	if err := c.CheckRedirect(next, []*http.Request{prev}); err != http.ErrUseLastResponse {
		t.Fatalf("https -> http redirect: got %v, want ErrUseLastResponse", err)
	}
}

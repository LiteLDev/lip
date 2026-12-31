package fetch

import (
	"bytes"
	"context"
	"errors"
	"math/rand/v2"
	"net/http"
	"net/http/httptest"
	"os"
	"path/filepath"
	"sync"
	"sync/atomic"
	"testing"
	"time"

	"github.com/LiteLDev/lip/sdk/go/internal/githubproxy"
	"github.com/LiteLDev/lip/sdk/go/internal/httpclient"
)

func TestMain(m *testing.M) {
	httpclient.RetryBackoff = time.Millisecond
	os.Exit(m.Run())
}

func bigBody() []byte {
	b := make([]byte, 5<<20+123)
	rand.NewChaCha8([32]byte{1}).Read(b)
	return b
}

func TestSegmentedDownload(t *testing.T) {
	old := segmentThreshold
	segmentThreshold = 1 << 20
	defer func() { segmentThreshold = old }()
	body := bigBody()
	for _, mode := range []string{"ok", "ignore", "fail", "short"} {
		t.Run(mode, func(t *testing.T) {
			var ranged, full atomic.Int32
			srv := httptest.NewTLSServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
				if r.Header.Get("Range") == "" {
					full.Add(1)
				} else {
					ranged.Add(1)
					switch mode {
					case "ignore":
						r.Header.Del("Range")
					case "fail":
						w.WriteHeader(500)
						return
					case "short":
						rec := httptest.NewRecorder()
						http.ServeContent(rec, r, "", time.Time{}, bytes.NewReader(body))
						w.Header().Set("Content-Range", rec.Header().Get("Content-Range"))
						w.WriteHeader(206)
						w.Write(rec.Body.Bytes()[:100])
						return
					}
				}
				w.Header().Set("ETag", `"v1"`)
				http.ServeContent(w, r, "", time.Time{}, bytes.NewReader(body))
			}))
			defer srv.Close()
			dest := filepath.Join(t.TempDir(), "f")
			rec := &recorder{}
			if err := DownloadFile(t.Context(), tlsClient(srv), "https://example.com/f", dest, rec); err != nil {
				t.Fatal(err)
			}
			if got, _ := os.ReadFile(dest); !bytes.Equal(got, body) {
				t.Fatal("content differs")
			}
			if ranged.Load() == 0 {
				t.Error("no ranged request")
			}
			if want := map[bool]int32{true: 1, false: 2}[mode == "ok"]; full.Load() != want {
				t.Errorf("%d full requests, want %d", full.Load(), want)
			}
			last := rec.progress[len(rec.progress)-1]
			if !last.Done || last.Current != int64(len(body)) {
				t.Errorf("last progress %+v", last)
			}
			if len(extraConnections) != 0 {
				t.Error("connections not released")
			}
		})
	}
}

func TestDownloadRetries(t *testing.T) {
	for _, tc := range []struct {
		status, failures, calls int
		after                   string
		ok                      bool
	}{{503, 2, 3, "", true}, {429, 1, 2, "0", true}, {503, 9, 3, "", false}, {429, 9, 1, "3600", false}, {500, 9, 1, "", false}} {
		var n atomic.Int32
		srv := httptest.NewTLSServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
			if int(n.Add(1)) <= tc.failures {
				if tc.after != "" {
					w.Header().Set("Retry-After", tc.after)
				}
				w.WriteHeader(tc.status)
				return
			}
			w.Write([]byte("x"))
		}))
		err := DownloadFile(t.Context(), tlsClient(srv), "https://example.com/f", filepath.Join(t.TempDir(), "f"), nil)
		srv.Close()
		if (err == nil) != tc.ok || int(n.Load()) != tc.calls {
			t.Errorf("%+v: err %v, %d calls", tc, err, n.Load())
		}
	}
}

type rtFunc func(*http.Request) (*http.Response, error)

func (f rtFunc) RoundTrip(r *http.Request) (*http.Response, error) { return f(r) }

func TestUnreachableProxyIsSkipped(t *testing.T) {
	srv := httptest.NewTLSServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) { w.Write([]byte("x")) }))
	defer srv.Close()
	inner := tlsClient(srv).Transport
	var proxied atomic.Int32
	client := &http.Client{Transport: rtFunc(func(r *http.Request) (*http.Response, error) {
		if r.URL.Host == "proxy.example" {
			proxied.Add(1)
			return nil, errors.New("refused")
		}
		return inner.RoundTrip(r)
	})}
	c, _ := newTestHTTPCache(t)
	ctx := githubproxy.WithState(t.Context())
	for _, u := range []string{"https://github.com/a", "https://github.com/b"} {
		if _, err := c.DownloadZipURL(ctx, u, "https://proxy.example", client, func(string) error { return nil }); err != nil {
			t.Fatal(err)
		}
	}
	if proxied.Load() != 1 {
		t.Errorf("%d proxied requests", proxied.Load())
	}
}

func TestSharedDownload(t *testing.T) {
	var n atomic.Int32
	entered, free := make(chan struct{}, 8), make(chan struct{})
	srv := httptest.NewTLSServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		n.Add(1)
		entered <- struct{}{}
		<-free
		w.Write([]byte("x"))
	}))
	defer srv.Close()
	dir := t.TempDir()
	var validated atomic.Int32
	get := func(ctx context.Context) error {
		c := NewHTTPCache(dir, nil)
		c.Shared = true
		_, err := c.DownloadZipURL(ctx, "https://example.com/f", "", tlsClient(srv), func(string) error { validated.Add(1); return nil })
		return err
	}
	ctx, cancel := context.WithCancel(t.Context())
	first := make(chan error)
	go func() { first <- get(ctx) }()
	<-entered
	var wg sync.WaitGroup
	for range 3 {
		wg.Go(func() {
			if err := get(t.Context()); err != nil {
				t.Error(err)
			}
		})
	}
	time.Sleep(100 * time.Millisecond)
	cancel()
	if err := <-first; !errors.Is(err, context.Canceled) {
		t.Errorf("first = %v", err)
	}
	close(free)
	wg.Wait()
	if n.Load() != 1 || validated.Load() != 4 {
		t.Errorf("%d downloads, %d validations", n.Load(), validated.Load())
	}
}

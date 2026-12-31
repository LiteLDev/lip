package gitproto

import (
	"bytes"
	"context"
	"errors"
	"net/http"
	"sync"
	"sync/atomic"
	"testing"
	"time"

	"github.com/LiteLDev/lip/sdk/go/internal/githubproxy"
	"github.com/LiteLDev/lip/sdk/go/internal/gitpack"
)

func TestSharedFetchesSurviveCancellation(t *testing.T) {
	pack, tagID, _ := createRepositoryPack(false)
	var b packBuilder
	b.add(gitpack.ObjBlob, sReadme)
	b.add(gitpack.ObjBlob, sScript)
	ids := []string{objectID(gitpack.ObjBlob, sReadme), objectID(gitpack.ObjBlob, sScript)}
	for name, tc := range map[string]struct {
		pack []byte
		do   func(context.Context, *RemoteClient) error
	}{
		"tree": {pack, func(ctx context.Context, c *RemoteClient) error {
			_, err := c.ListTree(ctx, testRepoURL, tagID)
			return err
		}},
		"blobs": {b.build(), func(ctx context.Context, c *RemoteClient) error {
			n := 0
			err := c.FetchBlobs(ctx, testRepoURL, ids, func(_ string, d []byte) error {
				if bytes.Equal(d, sReadme) || bytes.Equal(d, sScript) {
					n++
				}
				return nil
			})
			if err == nil && n != 2 {
				return errors.New("missing blobs")
			}
			return err
		}},
	} {
		t.Run(name, func(t *testing.T) {
			entered, free := make(chan struct{}, 4), make(chan struct{})
			h := newHosts(map[string]http.HandlerFunc{"example.com": func(w http.ResponseWriter, r *http.Request) {
				entered <- struct{}{}
				select {
				case <-free:
					w.Write(fetchResponse(tc.pack, false))
				case <-r.Context().Done():
				}
			}})
			cache := NewObjectCache(DefaultObjectCacheBytes)
			mk := func() *RemoteClient { c := h.client(""); c.Objects, c.Shared = cache, true; return c }
			ctx, cancel := context.WithCancel(t.Context())
			first, second := make(chan error, 1), make(chan error, 1)
			go func() { first <- tc.do(ctx, mk()) }()
			<-entered
			go func() { second <- tc.do(t.Context(), mk()) }()
			time.Sleep(100 * time.Millisecond)
			cancel()
			if err := <-first; !errors.Is(err, context.Canceled) {
				t.Errorf("first = %v", err)
			}
			close(free)
			if err := <-second; err != nil {
				t.Fatal(err)
			}
			if n := len(h.posts()); n != 1 {
				t.Errorf("%d fetches", n)
			}
		})
	}
}

func TestTimeoutSkipsDiscovery(t *testing.T) {
	old := commandTimeout
	commandTimeout = 50 * time.Millisecond
	defer func() { commandTimeout = old }()
	var gets, posts atomic.Int32
	c := &RemoteClient{TempDir: testPackDir, HTTP: &http.Client{Transport: roundTripFunc(func(r *http.Request) (*http.Response, error) {
		if r.Method == http.MethodGet {
			gets.Add(1)
		} else {
			posts.Add(1)
		}
		<-r.Context().Done()
		return nil, r.Context().Err()
	})}}
	_, err := c.ListRefs(t.Context(), testRepoURL, nil)
	var re *RequestError
	if !errors.As(err, &re) || gets.Load() != 0 || posts.Load() != 1 {
		t.Errorf("err %v, %d gets, %d posts", err, gets.Load(), posts.Load())
	}
}

func TestRemoteRetriesUnavailable(t *testing.T) {
	var n atomic.Int32
	h := newHosts(map[string]http.HandlerFunc{"example.com": func(w http.ResponseWriter, r *http.Request) {
		if n.Add(1) < 3 {
			w.WriteHeader(503)
			return
		}
		w.Write(pkt("0000"))
	}})
	if _, err := h.client("").ListRefs(t.Context(), testRepoURL, nil); err != nil || n.Load() != 3 {
		t.Errorf("err %v after %d calls", err, n.Load())
	}
}

func TestUnreachableProxySkippedForOperation(t *testing.T) {
	h := newHosts(map[string]http.HandlerFunc{"github.com": gitHandler(allFeatures, fixed(pkt("0000")))})
	var mu sync.Mutex
	proxied := 0
	c := &RemoteClient{GithubProxy: "https://proxy.example", TempDir: testPackDir,
		HTTP: &http.Client{Transport: roundTripFunc(func(r *http.Request) (*http.Response, error) {
			if r.URL.Host == "proxy.example" {
				mu.Lock()
				proxied++
				mu.Unlock()
				return nil, errors.New("refused")
			}
			return h.RoundTrip(r)
		})}}
	ctx := githubproxy.WithState(t.Context())
	if _, err := c.ListRefs(ctx, "https://github.com/a/b.git", nil); err != nil {
		t.Fatal(err)
	}
	before := proxied
	if _, err := c.ListRefs(ctx, "https://github.com/a/c.git", nil); err != nil {
		t.Fatal(err)
	}
	if before == 0 || proxied != before {
		t.Errorf("proxied %d then %d", before, proxied)
	}
}

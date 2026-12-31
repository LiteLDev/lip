package fetch

import (
	"context"
	"errors"
	"fmt"
	"io"
	"net/http"
	"os"
	"strings"
	"sync"
	"sync/atomic"
	"time"

	"github.com/LiteLDev/lip/sdk/go/internal/httpclient"
	"github.com/LiteLDev/lip/sdk/go/internal/par"
)

// segmentThreshold is the size from which a download is split. A variable
// for tests.
var segmentThreshold int64 = 16 << 20

const (
	maxSegments = 4
	// minSegment is the smallest part one connection downloads.
	minSegment = 1 << 20
)

// extraConnections bounds the connections that segmented downloads of the
// process open beyond their first one. They are only taken when free.
var extraConnections = par.NewSemaphore(12)

func canSegment(resp *http.Response) bool {
	return resp.StatusCode == http.StatusOK && resp.ContentLength >= segmentThreshold && !resp.Uncompressed &&
		strings.EqualFold(strings.TrimSpace(resp.Header.Get("Accept-Ranges")), "bytes") &&
		resp.Header.Get("Content-Encoding") == ""
}

var errNoSegments = errors.New("segmented download not possible")

// downloadSegments writes the body of resp to file in segments, each at its
// offset. The first segment is read from resp.
func downloadSegments(ctx context.Context, client *http.Client, rawURL string, resp *http.Response,
	file *os.File, tr *transferReporter) error {
	length := resp.ContentLength
	parts := int(min(maxSegments, max(length/minSegment, 2)))
	taken := 0
	for taken < parts-1 && extraConnections.TryAcquire() {
		taken++
	}
	defer func() {
		for range taken {
			extraConnections.Release()
		}
	}()
	if taken == 0 {
		return errNoSegments
	}
	parts = taken + 1

	target := rawURL
	if resp.Request != nil && resp.Request.URL != nil {
		target = resp.Request.URL.String()
	}
	etag := resp.Header.Get("ETag")
	validator := etag
	if strings.HasPrefix(validator, "W/") {
		validator = ""
	}
	if validator == "" {
		validator = resp.Header.Get("Last-Modified")
	}

	work, cancel := context.WithCancel(ctx)
	defer cancel()
	var mu sync.Mutex
	var done int64
	add := func(n int) {
		mu.Lock()
		done += int64(n)
		tr.update(done)
		mu.Unlock()
	}
	idle := downloadIdleTimeout

	copyRange := func(body io.Reader, off, n int64, timer *time.Timer) error {
		buf := make([]byte, downloadBufferSize)
		for n > 0 {
			if err := work.Err(); err != nil {
				return err
			}
			got, err := body.Read(buf[:min(int64(len(buf)), n)])
			timer.Reset(idle)
			if got > 0 {
				if _, werr := file.WriteAt(buf[:got], off); werr != nil {
					return wrapFileError(fmt.Sprintf("Could not write the download of %s to %s.", rawURL, file.Name()), werr)
				}
				off += int64(got)
				n -= int64(got)
				add(got)
			}
			if err != nil && n > 0 {
				return err
			}
		}
		return nil
	}

	size := (length + int64(parts) - 1) / int64(parts)
	var failed atomic.Pointer[error]
	var wg sync.WaitGroup
	run := func(fn func() error) {
		wg.Go(func() {
			if err := par.Safe(fn); err != nil {
				failed.CompareAndSwap(nil, &err)
				cancel()
			}
		})
	}
	run(func() error {
		stop := context.AfterFunc(work, func() { resp.Body.Close() })
		defer stop()
		timer := time.AfterFunc(idle, func() { resp.Body.Close() })
		defer timer.Stop()
		return copyRange(resp.Body, 0, size, timer)
	})
	for i := 1; i < parts; i++ {
		start := int64(i) * size
		end := min(start+size, length) - 1
		if start > end {
			break
		}
		run(func() error {
			sctx, scancel := context.WithCancel(work)
			defer scancel()
			timer := time.AfterFunc(idle, scancel)
			defer timer.Stop()
			req, err := http.NewRequestWithContext(sctx, http.MethodGet, target, nil)
			if err != nil {
				return err
			}
			req.Header.Set("Range", fmt.Sprintf("bytes=%d-%d", start, end))
			req.Header.Set("Accept-Encoding", "identity")
			if validator != "" {
				req.Header.Set("If-Range", validator)
			}
			r, err := httpclient.Do(client, req, func() { timer.Reset(idle) })
			if err != nil {
				return err
			}
			defer r.Body.Close()
			want := fmt.Sprintf("bytes %d-%d/%d", start, end, length)
			if r.StatusCode != http.StatusPartialContent || strings.TrimSpace(r.Header.Get("Content-Range")) != want {
				return errNoSegments
			}
			if e := r.Header.Get("ETag"); etag != "" && e != "" && e != etag {
				return errNoSegments
			}
			return copyRange(r.Body, start, end-start+1, timer)
		})
	}
	wg.Wait()
	if err := failed.Load(); err != nil {
		return *err
	}
	return nil
}

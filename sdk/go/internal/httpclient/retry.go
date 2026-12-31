package httpclient

import (
	"context"
	"io"
	"net/http"
	"strconv"
	"strings"
	"time"
)

// Retries of requests answered 429 or 503.
var (
	// RetryBackoff is the wait before the first retry; it doubles.
	RetryBackoff = 250 * time.Millisecond
)

const (
	maxRetries    = 2
	maxRetryAfter = 10 * time.Second
)

// Retryable reports whether a response of status is worth retrying.
func Retryable(status int) bool {
	return status == http.StatusTooManyRequests || status == http.StatusServiceUnavailable
}

// Do sends req, retrying a bounded number of times when the server answers
// 429 or 503. It waits as Retry-After asks, up to a bound; a longer wait
// gives up at once. alive, when set, is called before each wait.
func Do(client *http.Client, req *http.Request, alive func()) (*http.Response, error) {
	ctx := req.Context()
	wait := RetryBackoff
	for attempt := 0; ; attempt++ {
		resp, err := client.Do(req)
		if err != nil || !Retryable(resp.StatusCode) || attempt == maxRetries {
			return resp, err
		}
		delay := wait
		if after, ok := retryAfter(resp.Header.Get("Retry-After")); ok {
			if after > maxRetryAfter {
				return resp, nil
			}
			delay = after
		}
		next := req.Clone(ctx)
		if req.Body != nil && req.Body != http.NoBody {
			if req.GetBody == nil {
				return resp, nil
			}
			if next.Body, err = req.GetBody(); err != nil {
				return resp, nil
			}
		}
		if alive != nil {
			alive()
		}
		_, _ = io.CopyN(io.Discard, resp.Body, 64<<10)
		resp.Body.Close()
		if err := sleep(ctx, delay); err != nil {
			return nil, err
		}
		if alive != nil {
			alive()
		}
		req = next
		wait *= 2
	}
}

func retryAfter(v string) (time.Duration, bool) {
	v = strings.TrimSpace(v)
	if v == "" {
		return 0, false
	}
	if n, err := strconv.ParseInt(v, 10, 64); err == nil {
		if n < 0 {
			return 0, false
		}
		if n > int64(maxRetryAfter/time.Second) {
			return maxRetryAfter + time.Second, true
		}
		return time.Duration(n) * time.Second, true
	}
	if t, err := http.ParseTime(v); err == nil {
		return max(time.Until(t), 0), true
	}
	return 0, false
}

func sleep(ctx context.Context, d time.Duration) error {
	t := time.NewTimer(d)
	defer t.Stop()
	select {
	case <-t.C:
		return nil
	case <-ctx.Done():
		return ctx.Err()
	}
}

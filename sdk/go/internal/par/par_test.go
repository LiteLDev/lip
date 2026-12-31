package par

import (
	"context"
	"errors"
	"fmt"
	"testing"
	"time"
)

func TestForEachFirstError(t *testing.T) {
	err := ForEach(20, 4, func(i int) error {
		if i == 3 {
			time.Sleep(10 * time.Millisecond)
		}
		if i == 3 || i == 9 {
			return fmt.Errorf("%d", i)
		}
		return nil
	})
	if err == nil || err.Error() != "3" {
		t.Fatal(err)
	}
	var pe *PanicError
	if err := ForEach(4, 2, func(int) error { panic("x") }); !errors.As(err, &pe) {
		t.Fatal(err)
	}
}

func TestGroupAbortsWhenAllLeave(t *testing.T) {
	var g Group[string, int]
	stopped := false
	started := make(chan struct{})
	c1, _ := g.Start(t.Context(), "k", func(ctx context.Context) (int, error) {
		close(started)
		<-ctx.Done()
		stopped = true
		return 0, ctx.Err()
	})
	c2, leader := g.Start(t.Context(), "k", nil)
	if leader {
		t.Fatal("not shared")
	}
	<-started
	ctx, cancel := context.WithCancel(t.Context())
	cancel()
	if _, err := c1.Wait(ctx); !errors.Is(err, context.Canceled) || stopped {
		t.Fatal("aborted early")
	}
	if _, err := c2.Wait(ctx); !errors.Is(err, context.Canceled) || !stopped {
		t.Fatal("not aborted")
	}
	if v, err := g.Do(t.Context(), "k", func(context.Context) (int, error) { return 1, nil }); v != 1 || err != nil {
		t.Fatal(v, err)
	}
}

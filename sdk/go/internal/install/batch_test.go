package install

import (
	"context"
	"fmt"
	"strings"
	"testing"

	"github.com/LiteLDev/lip/sdk/go/internal/pkgmodel"
)

type parSource struct{ *memSource }

func (parSource) ConcurrentReads() bool { return true }

func manyFiles(n int) *memSource {
	var pairs []string
	for i := range n {
		pairs = append(pairs, fmt.Sprintf("d%d/f%02d", i%3, i), fmt.Sprint("content ", i))
	}
	return src(pairs...)
}

func TestBatchedWritesMatchSerialWrites(t *testing.T) {
	entry := pkgmodel.Entry{Assets: selfAsset(place("", "out/")), Preserve: []string{"out/d0/f03"},
		Hooks: pkgmodel.Hooks{PreInstall: []string{"pre"}, PostInstall: []string{"post"}}}
	run := func(batched bool) (map[string]string, []string) {
		h := newHarness(t)
		h.addFile("out/d0/f03", "kept")
		h.addFile("out/d1/f07", "old")
		files := manyFiles(30)
		p := h.pkg(entry, files)
		if batched {
			p.Archive = parSource{files}
		}
		h.onRun = func(cmd string) {
			if got := h.fileExists("out/d2/f29"); got != (cmd == "post") {
				t.Errorf("%s: last file exists = %v", cmd, got)
			}
		}
		owned := h.mustInstall(p, h.opts())
		return h.snapshot(), owned
	}
	want, wantOwned := run(false)
	got, gotOwned := run(true)
	if fmt.Sprint(want) != fmt.Sprint(got) || fmt.Sprint(wantOwned) != fmt.Sprint(gotOwned) {
		t.Errorf("batched differs:\n%v\n%v", got, want)
	}
}

func TestBatchedWritesRollBack(t *testing.T) {
	h := newHarness(t)
	h.addFile("out/d1/f07", "old")
	before := h.snapshot()
	files := manyFiles(30)
	p := h.pkg(pkgmodel.Entry{Assets: selfAsset(place("", "out/"))}, parSource{files})
	plan, err := h.inst.PlanInstall(context.Background(), NewView(), h.opts(), p)
	if err != nil {
		t.Fatal(err)
	}
	if len(h.inst.batchOf(plan, plan.Steps, h.inst.Owners(h.root, nil), spellingCache{})) != 30 {
		t.Fatal("writes are not batched")
	}
	files.failing["d1/f10"], files.failing["d2/f20"] = true, true
	err = h.apply(context.Background(), plan)
	if err == nil || !strings.Contains(err.Error(), "out/d1/f10") {
		t.Fatalf("err = %v", err)
	}
	h.assertUnchanged(before)
}

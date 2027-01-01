package engine

import (
	"github.com/LiteLDev/lip/sdk/go/internal/host"
	"github.com/LiteLDev/lip/sdk/go/internal/report"
)

type engineBar struct {
	rep    host.Reporter
	p      report.Progress
	closed bool
}

func (e *Engine) newBar(stage report.Stage, unit report.Unit, message string, total int64) *engineBar {
	b := &engineBar{
		rep: e.rep,
		p:   report.Progress{ID: e.barID(), Stage: stage, Message: message, Total: total, Unit: unit},
	}
	b.rep.Progress(b.p.ToHost())
	return b
}

func (b *engineBar) update(cur int64, item string) {
	if b == nil || b.closed {
		return
	}
	b.p.Current = cur
	if item != "" {
		b.p.Item = item
	}
	b.rep.Progress(b.p.ToHost())
}

func (b *engineBar) step(cur int64, pkg, message string) {
	if b == nil || b.closed {
		return
	}
	b.p.Package = pkg
	b.p.Message = message
	b.update(cur, pkg)
}

func (b *engineBar) done() {
	if b == nil || b.closed {
		return
	}
	b.closed = true
	b.p.Done = true
	b.rep.Progress(b.p.ToHost())
}

func (b *engineBar) doneAt(cur int64) {
	if b == nil || b.closed {
		return
	}
	if cur > b.p.Current {
		b.p.Current = cur
	}
	b.done()
}

func orNop(r host.Reporter) host.Reporter {
	if r == nil {
		return report.Nop{}
	}
	return r
}

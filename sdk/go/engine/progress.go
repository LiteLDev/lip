package engine

import (
	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/report"
)

// Measured progress of the engine. Every value comes from counted work
// (packages, package files, objects); the installer reports its own place,
// remove and scripts bars, and fetch.DownloadFile its download bars.

// engineBar sends the updates of one engine-level bar (resolve, task).
// Methods are no-ops on a nil bar and after done, so a deferred done backs up
// an explicit one.
type engineBar struct {
	rep    host.Reporter
	p      report.Progress
	closed bool
}

// newBar opens a bar with a fresh id and reports its first update
// (Current 0).
func (e *Engine) newBar(stage report.Stage, unit report.Unit, message string, total int64) *engineBar {
	b := &engineBar{
		rep: e.rep,
		p:   report.Progress{ID: e.newID(), Stage: stage, Message: message, Total: total, Unit: unit},
	}
	b.rep.Progress(b.p)
	return b
}

// update reports cur as the amount done, working on item when not empty.
func (b *engineBar) update(cur int64, item string) {
	if b == nil || b.closed {
		return
	}
	b.p.Current = cur
	if item != "" {
		b.p.Item = item
	}
	b.rep.Progress(b.p)
}

// step reports cur package steps done, now working on pkg.
func (b *engineBar) step(cur int64, pkg, message string) {
	if b == nil || b.closed {
		return
	}
	b.p.Package = pkg
	b.p.Message = message
	b.update(cur, pkg)
}

// done reports the last update of the bar with the amount done so far.
func (b *engineBar) done() {
	if b == nil || b.closed {
		return
	}
	b.closed = true
	b.p.Done = true
	b.rep.Progress(b.p)
}

// doneAt is done with cur as the amount done when it is more than the amount
// last reported, so a bar ended early still counts finished work.
func (b *engineBar) doneAt(cur int64) {
	if b == nil || b.closed {
		return
	}
	if cur > b.p.Current {
		b.p.Current = cur
	}
	b.done()
}

// orNop is r, or report.Nop when r is nil.
func orNop(r host.Reporter) host.Reporter {
	if r == nil {
		return report.Nop{}
	}
	return r
}

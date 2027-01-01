// Package report provides internal progress helpers backed by host.Progress.
package report

import "github.com/LiteLDev/lip/sdk/go/internal/host"

type Stage = host.ProgressStage
type Unit = host.ProgressUnit

const (
	StageTask       = host.StageTask
	StageResolve    = host.StageResolve
	StageGitFetch   = host.StageGitFetch
	StageDownload   = host.StageDownload
	StageExtract    = host.StageExtract
	StagePlace      = host.StagePlace
	StageScripts    = host.StageScripts
	StageRemove     = host.StageRemove
	StageCacheClean = host.StageCacheClean
)

const (
	UnitBytes    = host.UnitBytes
	UnitFiles    = host.UnitFiles
	UnitObjects  = host.UnitObjects
	UnitBlobs    = host.UnitBlobs
	UnitPackages = host.UnitPackages
	UnitCommands = host.UnitCommands
)

// Progress is an internal progress update converted to host.Progress when sent
// to host.Reporter.
type Progress struct {
	ID      string
	Stage   Stage
	Package string
	Message string
	Current int64
	Total   int64
	Unit    Unit
	Item    string
	Done    bool
}

// ToHost converts an internal Progress to host.Progress.
func (p Progress) ToHost() host.Progress {
	var pkg *string
	if p.Package != "" {
		s := p.Package
		pkg = &s
	}
	return host.Progress{
		ID:      p.ID,
		Stage:   p.Stage,
		Package: pkg,
		Unit:    p.Unit,
		Current: p.Current,
		Total:   p.Total,
		Done:    p.Done,
	}
}

// Percentage returns Current out of Total in [0, 100].
func (p Progress) Percentage() float64 {
	if p.Total <= 0 {
		if p.Done {
			return 100
		}
		return 0
	}
	cur := p.Current
	if cur < 0 {
		cur = 0
	}
	if cur > p.Total {
		cur = p.Total
	}
	return float64(cur) * 100 / float64(p.Total)
}

// Nop is a host.Reporter that discards everything.
type Nop struct{}

func (Nop) Info(string)            {}
func (Nop) Success(string)         {}
func (Nop) Warning(string)         {}
func (Nop) Error(string)           {}
func (Nop) Progress(host.Progress) {}

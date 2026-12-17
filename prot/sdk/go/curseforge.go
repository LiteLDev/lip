// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API (prot/lip-protocol.7.scd). What the declarations do is
// defined by prot/lip-sdk.3.scd and the other pages of prot/.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package curseforge provides the CurseForge API client, file version
// formatting and file grouping (prot/lip-sdk.3.scd, "curseforge";
// prot/lip-package.7.scd, "CurseForge").
package curseforge // import "github.com/LiteLDev/lip/sdk/go/curseforge"

import (
	"context"
	"time"

	"github.com/LiteLDev/lip/sdk/go/host"
)

// CurseForgeClient reads the CurseForge API using the host's API key and HTTP
// transport.
type CurseForgeClient struct {
	APIKey string `json:"apiKey"`
	// contains filtered or unexported fields
}

// Open opens a CurseForgeClient with apiKey and host.
func Open(apiKey string, h host.Host) *CurseForgeClient { panic("stub") }

// Packages lists the package versions of curseforge.com/<project>
// (prot/lip-package.7.scd, "CurseForge").
func (c *CurseForgeClient) Packages(ctx context.Context, project int64) ([]string, error) {
	panic("stub")
}

// Browse lists a page of up to 50 CurseForge projects (at most 10000 total;
// prot/lip-tui.1.scd, "CurseForge").
func (c *CurseForgeClient) Browse(ctx context.Context, search *string, sort, index int) (*CurseForgeFeed, error) {
	panic("stub")
}

// CurseForgeFile holds metadata of one file of a CurseForge project for
// FileGroups.
type CurseForgeFile struct {
	ID           int64     `json:"id"`
	FileName     string    `json:"fileName"`
	ReleaseType  int       `json:"releaseType"`
	GameVersions []string  `json:"gameVersions"`
	FileDate     time.Time `json:"fileDate"`
}

// CurseForgeFeed is one page of CurseForge browsing results.
type CurseForgeFeed struct {
	Items []CurseForgeProject `json:"items"`
	Total int64               `json:"total"`
}

// CurseForgeProject is a CurseForge project in a browsing feed.
type CurseForgeProject struct {
	ID           string   `json:"id"`
	Name         string   `json:"name"`
	Summary      string   `json:"summary"`
	Owner        string   `json:"owner"`
	Tags         []string `json:"tags"`
	GameVersions []string `json:"gameVersions"`
	Downloads    *int64   `json:"downloads,omitempty"`
	Updated      string   `json:"updated"`
	Created      string   `json:"created"`
	URL          string   `json:"url"`
}

// FileVersion returns the package version string for fileID and releaseType.
func FileVersion(fileID int64, releaseType int) string { panic("stub") }

// FileGroups groups files released together as one add-on, mapping each file
// id to the ids in its group.
func FileGroups(files []CurseForgeFile) map[int64][]int64 { panic("stub") }

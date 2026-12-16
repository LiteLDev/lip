// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package curseforge reads CurseForge (https://www.curseforge.com/minecraft-bedrock)
// with an API key that the host gives: the browsing feed of a search
// (prot/lip-tui.1.scd, "CurseForge"), the versions and the description of
// a project, and the versions and groups of the files of a project
// (prot/lip-package.7.scd, "CurseForge"). It keeps nothing on disk.
//
// A project is named by the package id curseforge.com/<id> (IsProject).
// Without an API key (a nil Reader) nothing is read: Client.Available is
// false and every read fails with catalog.ErrIndexUnavailable.
package curseforge // import "github.com/LiteLDev/lip/sdk/go/curseforge"

import (
	"context"
	"encoding/json"
	"net/http"
	"time"

	"github.com/LiteLDev/lip/sdk/go/catalog"
	"github.com/LiteLDev/lip/sdk/go/engine"
)

const (
	// APIURL is where the CurseForge API is.
	APIURL = engine.CurseForgeAPI
	// Host is the host of the package ids of CurseForge projects.
	Host = "curseforge.com"
	// BedrockGameID is the game id of Minecraft Bedrock.
	BedrockGameID = 78022
	// PageSize is how many projects a page of the search API has at most.
	PageSize = 50
	// Limit is how many projects the search API gives at most, from the
	// first.
	Limit = 10000
	// MaxAge is how long a feed, the classes and the details of projects
	// are kept (catalog.DefaultMaxAge).
	MaxAge = catalog.DefaultMaxAge
	// RequestTimeout bounds each request to the API.
	RequestTimeout = catalog.RequestTimeout
)

// ClassSlugs are the slugs of the classes of Minecraft Bedrock whose
// content a feed lists.
var ClassSlugs = []string{"addons", "maps", "worlds", "texture-packs", "scripts"}

// Reader reads a URL of the CurseForge API with the API key of the host
// (the header x-api-key), following redirects, and returns the body of a
// 2xx response.
type Reader = engine.CurseForgeReader

// HTTPReader is a Reader that sends HTTPS GET requests with hc (an HTTP
// client of httpclient.Transport and RequestTimeout when nil) and the
// header x-api-key; nil when apiKey is "", which reads nothing.
func HTTPReader(hc *http.Client, apiKey string) Reader { panic("stub") }

// IsProject reports whether a package id (or identity, with "#<variant>")
// names a project of CurseForge: curseforge.com/<id>, compared ASCII
// case-insensitively, <id> a decimal number without leading zeros.
func IsProject(id string) bool { panic("stub") }

// ProjectID is the id of the project that a package id names, "" when it
// names none (IsProject).
func ProjectID(id string) string { panic("stub") }

// FileInfo is what FileGroups reads of a file of a project.
type FileInfo = engine.CurseForgeFileInfo

// FileVersion is the version of the package of the file fileID of a
// project, whose release type (1 release, 2 beta, 3 alpha) is releaseType:
// <fileID>.0.0, -beta or -alpha.
func FileVersion(fileID, releaseType int64) string { panic("stub") }

// FileGroups are the files released together as the behavior pack and the
// resource pack of one add-on, which are one package: it maps the id of
// each file of such a pair to the ids of both, in ascending order
// (prot/lip-package.7.scd, "CurseForge").
func FileGroups(files []FileInfo) map[int64][]int64 { panic("stub") }

// Client reads CurseForge. Its zero value reads nothing.
type Client struct {
	// Read reads the API with the host's API key; nil reads nothing
	// (Available).
	Read Reader
	// Side and Platform are what the packages of the feed are listed for
	// (catalog.Package.Side and Platform); "" means catalog.DefaultSide and
	// catalog.DefaultPlatform.
	Side     string
	Platform string
	// Now tells the time; nil is time.Now.
	Now func() time.Time
	// contains filtered or unexported fields
}

// NewClient is a client that reads with read.
func NewClient(read Reader) *Client { panic("stub") }

// Available reports whether CurseForge can be read: not without an API key.
func (c *Client) Available() bool { panic("stub") }

// Classes are the ids of the classes of Minecraft Bedrock whose slug is one
// of ClassSlugs.
func (c *Client) Classes(ctx context.Context) (map[int64]bool, error) { panic("stub") }

// Feed is the feed of a search in an order (a sort of package catalog:
// catalog.SortRelevance and catalog.SortPopularity read the same feed,
// ordered by popularity; catalog.SortUpdated; catalog.SortNewest), kept for
// MaxAge. The search is trimmed of white space.
func (c *Client) Feed(search, sort string) *Feed { panic("stub") }

// Listing is what a feed read: the packages of the projects it lists, in
// the order of CurseForge, and whether every project of the order was read.
type Listing struct {
	Packages  []*catalog.Package
	Exhausted bool
}

// Feed is the projects of CurseForge that one search lists, in one order,
// read a page of the search API (PageSize projects) at a time, up to Limit.
// A project is listed when it is of one of the Classes and one of its
// latest files is a .mcaddon, .mcpack or .mcworld (compared ASCII
// case-insensitively). Its methods are safe for concurrent use.
type Feed struct {
	// contains filtered or unexported fields
}

// Listing is what was read.
func (f *Feed) Listing() Listing { panic("stub") }

// Reading reports whether a page is being read.
func (f *Feed) Reading() bool { panic("stub") }

// ReadNext reads the next page, unless every one was read; a call while a
// page is read waits for that one and returns its error. A page that cannot
// be read is catalog.ErrIndexUnavailable, and is read again on the next
// call.
func (f *Feed) ReadNext(ctx context.Context) error { panic("stub") }

// ProjectPackage is a project of a page of the search API as a package of
// the catalogue for side and platform, or nil when a feed does not list it
// (Feed). Its Identifier is curseforge.com/<id>; its GameVersions the games
// of its installable latest files (GameVersion), newest first; its Tags the
// slugs of its categories; its Owner and Author the first author; its
// Downloads the downloadCount rounded down; its ProjectURL the websiteUrl
// when it is https. It has no versions: Client.Detail reads them.
func ProjectPackage(raw json.RawMessage, classes map[int64]bool, side, platform string) *catalog.Package {
	panic("stub")
}

// GameVersion is a game version of CurseForge as the catalogue names it:
// 1.B.C for 1.B.C, 1.B.0 for 1.B, and 1.A.B for A.B and A.B.C when A is not
// 1 (CurseForge names the game 1.26.60 as 26.60), leading zeros dropped; ""
// for what is not one (prot/lip-package.7.scd, "CurseForge").
func GameVersion(v string) string { panic("stub") }

// Detail is a project as a package: its versions, the packages of its
// installable files, and its description as its README.
type Detail struct {
	// ID is curseforge.com/<id>.
	ID string `json:"id"`
	// Versions are the versions of its packages (FileVersion of each
	// installable file), from the highest to the lowest.
	Versions []string `json:"versions"`
	// Readme is its description as plain text (PlainText); "" when it has
	// none or it cannot be read.
	Readme string `json:"readme,omitempty"`
}

// LatestVersion is the highest version that is not a prerelease, else the
// highest; "" for none.
func (d *Detail) LatestVersion() string { panic("stub") }

// Detail reads a project: its installable files (an available .mcaddon,
// .mcpack or .mcworld with an https:// download URL, or for a project of
// the class "Shaders" of Minecraft (Java Edition) a .zip) as versions, read
// a page of 50 at a time, and its description. It is kept for MaxAge. A
// project of another game is catalog.ErrPackageNotFound; a failure to read
// it is catalog.ErrIndexUnavailable, or the context's error.
func (c *Client) Detail(ctx context.Context, id string) (*Detail, error) { panic("stub") }

// PlainText is the text of HTML: its tags removed, a line break for each
// break and end of a block, its entities decoded, each line trimmed, and no
// more than one empty line in a row.
func PlainText(h string) string { panic("stub") }

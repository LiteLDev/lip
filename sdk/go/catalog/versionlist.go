package catalog

import (
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"strings"

	"github.com/LiteLDev/lip/sdk/go/ids"
)

// ErrVersionNotFound (ERR_PKG_VERSION_NOT_FOUND): a package has no such
// version, or no versions.
var ErrVersionNotFound = errors.New(BlockVersionNotFound)

// ParsePackageVersions is the version list of a file of the catalogue
// (mods/<id>/index.json): the member "version" of each object of its array
// "versions" that is a non-empty string, in the order of the file,
// prereleases and versions read from a tooth.json included. A document that
// is not a JSON object has none.
func ParsePackageVersions(doc []byte) []string {
	out := []string{}
	for _, raw := range arrayMember(objectMembers(doc)["versions"]) {
		var v *string
		if json.Unmarshal(objectMembers(raw)["version"], &v) == nil && v != nil && *v != "" {
			out = append(out, *v)
		}
	}
	return out
}

// PackageVersions is the versions of a package as its file of the catalogue
// lists them (ParsePackageVersions of
// https://levimc.org/api/v5/mods/<id>/index.json), for an interface to show.
// It is a read of the catalogue, never a rule of resolution: the versions
// that the engine resolves come from the git version tags of the source
// of the package, for the packages of github.com/LiteLDev too
// (ids.VersionSourceOf). A variant after "#" and a ref after "@" are
// ignored, and a short id is expanded (ids.ExpandShort). An id that the
// catalogue has no file for is ErrPackageNotFound; any other failure is
// ErrIndexUnavailable, or the context's error.
func (c *Client) PackageVersions(ctx context.Context, id string) ([]string, error) {
	id = strings.TrimSpace(id)
	if i := strings.IndexAny(id, "#@"); i >= 0 {
		id = id[:i]
	}
	id = ids.ExpandShort(id)
	u := DetailURL(c.base(), id)
	if u == "" {
		return nil, fmt.Errorf("%w: %q is no package id", ErrPackageNotFound, id)
	}
	body, _, _, err := c.fetchDocument(ctx, u, Validator{})
	if err != nil {
		return nil, err
	}
	return ParsePackageVersions(body), nil
}

// Readme is the README of the mod to show in an interface whose language is
// language ("en", "zh-Hans" or "zh-Hant"), as levimc.org picks it: the one
// in that language (tags compared ASCII case-insensitively); for Chinese,
// else the one in the other script, else any other Chinese one ("zh",
// "zh-*", "zh_*"); else the first. Readmes without text are left out. ""
// when there is none.
func (d *Detail) Readme(language string) string {
	var readmes []Readme
	for _, r := range d.Readmes {
		if r.Text != "" {
			readmes = append(readmes, r)
		}
	}
	language = asciiLower(language)
	wanted := []string{language}
	switch language {
	case "zh-hans":
		wanted = []string{"zh-hans", "zh-hant"}
	case "zh-hant":
		wanted = []string{"zh-hant", "zh-hans"}
	}
	for _, lang := range wanted {
		for _, r := range readmes {
			if asciiLower(r.Lang) == lang {
				return r.Text
			}
		}
	}
	if strings.HasPrefix(language, "zh") {
		for _, r := range readmes {
			l := asciiLower(r.Lang)
			if l == "zh" || strings.HasPrefix(l, "zh-") || strings.HasPrefix(l, "zh_") {
				return r.Text
			}
		}
	}
	if len(readmes) > 0 {
		return readmes[0].Text
	}
	return ""
}

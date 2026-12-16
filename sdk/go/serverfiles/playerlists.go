package serverfiles

import (
	"errors"
	"fmt"
	"slices"

	"github.com/LiteLDev/lip/sdk/go/modconfig"
)

// The player lists of the server, at the workspace root: arrays of objects,
// read as [] when the file does not exist (prot/lip-tui.1.scd,
// "Configuration").
const (
	AllowlistFileName   = "allowlist.json"
	PermissionsFileName = "permissions.json"
)

// Permissions are the permissions a player of permissions.json may have.
var Permissions = []string{"operator", "member", "visitor"}

// ParsePlayerList reads one of the player lists: a JSON text that may hold
// comments and trailing commas, which must be an array. nil data is a file
// that does not exist, the empty array.
func ParsePlayerList(data []byte) (*modconfig.Node, error) {
	if data == nil {
		return &modconfig.Node{Type: modconfig.TypeArray}, nil
	}
	v, err := modconfig.Parse(modconfig.FormatJSON, data)
	if err != nil {
		return nil, err
	}
	n := modconfig.FromValue(v)
	if n.Type != modconfig.TypeArray {
		return nil, errors.New("The file does not hold an array.")
	}
	return n, nil
}

// SerializePlayerList is the text of the file that holds a player list: a
// JSON file without comments, the members of each object in their order.
func SerializePlayerList(list *modconfig.Node) ([]byte, error) {
	v, err := list.Value()
	if err != nil {
		return nil, err
	}
	return modconfig.Marshal(modconfig.FormatJSON, v)
}

// Allow adds a player to the allowlist, as the server writes one: with
// ignoresPlayerLimit false, the name, and the xuid when it is not "".
func Allow(allowlist *modconfig.Node, name, xuid string) {
	player := &modconfig.Node{Type: modconfig.TypeObject,
		Keys: []string{"ignoresPlayerLimit", "name"},
		Children: []*modconfig.Node{
			{Type: modconfig.TypeBoolean, Bool: false},
			{Type: modconfig.TypeString, Text: name},
		}}
	if xuid != "" {
		player.Keys = append(player.Keys, "xuid")
		player.Children = append(player.Children, &modconfig.Node{Type: modconfig.TypeString, Text: xuid})
	}
	allowlist.Children = append(allowlist.Children, player)
}

// SetPermission gives a player a permission (one of Permissions): it changes
// the first entry whose xuid is the string xuid, or adds one. Another
// permission fails, changing nothing.
func SetPermission(permissions *modconfig.Node, xuid, permission string) error {
	if !slices.Contains(Permissions, permission) {
		return fmt.Errorf("There is no permission %s.", permission)
	}
	value := &modconfig.Node{Type: modconfig.TypeString, Text: permission}
	for _, entry := range permissions.Children {
		if entry.Type != modconfig.TypeObject {
			continue
		}
		if i := member(entry, "xuid"); i < 0 || entry.Children[i].Type != modconfig.TypeString ||
			entry.Children[i].Text != xuid {
			continue
		}
		if i := member(entry, "permission"); i >= 0 {
			entry.Children[i] = value
		} else {
			entry.Keys = append(entry.Keys, "permission")
			entry.Children = append(entry.Children, value)
		}
		return nil
	}
	permissions.Children = append(permissions.Children, &modconfig.Node{Type: modconfig.TypeObject,
		Keys:     []string{"permission", "xuid"},
		Children: []*modconfig.Node{value, {Type: modconfig.TypeString, Text: xuid}}})
	return nil
}

// PlayerText is the string member of an entry of a player list; "" when it
// has none.
func PlayerText(entry *modconfig.Node, name string) string {
	if entry == nil || entry.Type != modconfig.TypeObject {
		return ""
	}
	if i := member(entry, name); i >= 0 && entry.Children[i].Type == modconfig.TypeString {
		return entry.Children[i].Text
	}
	return ""
}

// member is the index of the member name of an object, -1 when it has none.
func member(n *modconfig.Node, name string) int {
	for i := len(n.Keys) - 1; i >= 0; i-- {
		if n.Keys[i] == name && i < len(n.Children) {
			return i
		}
	}
	return -1
}

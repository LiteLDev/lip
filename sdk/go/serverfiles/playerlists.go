package serverfiles

import (
	"fmt"
	"slices"
	"strings"

	lip "github.com/LiteLDev/lip/sdk/go"
	"github.com/LiteLDev/lip/sdk/go/internal/doc"
)

// Player represents an entry in allowlist.json or permissions.json.
type Player struct {
	Name       string  `json:"name"`
	Xuid       *string `json:"xuid,omitempty"`
	Permission *string `json:"permission,omitempty"`
}

var validPermissions = []string{"operator", "member", "visitor"}

func parsePlayerList(text string) ([]any, error) {
	trimmed := strings.TrimSpace(text)
	if trimmed == "" {
		return []any{}, nil
	}
	v, err := doc.ParseJSON(stripJSONExtensions([]byte(text)), "the player list")
	if err != nil {
		return nil, &lip.Error{Code: lip.CodeJSONParse, Message: err.Error(), Err: err}
	}
	arr, ok := v.([]any)
	if !ok {
		return nil, &lip.Error{Code: lip.CodeJSONParse, Message: "The file does not hold an array."}
	}
	return arr, nil
}

func marshalPlayerList(arr []any) string {
	return string(doc.MarshalJSONFile(arr))
}

func objectString(obj *doc.Object, key string) string {
	if obj == nil {
		return ""
	}
	if v, ok := obj.Get(key); ok {
		if s, ok := v.(string); ok {
			return s
		}
	}
	return ""
}

// AddPlayer adds player to list ("allowlist" or "permissions") in JSON text
// and returns the updated JSON text.
func AddPlayer(text, list string, player Player) (string, error) {
	switch list {
	case "allowlist":
		if strings.TrimSpace(player.Name) == "" {
			return "", &lip.Error{Code: lip.CodeInvalidArgument, Message: "player name must not be empty"}
		}
		arr, err := parsePlayerList(text)
		if err != nil {
			return "", err
		}
		entry := doc.NewObject()
		entry.Set("ignoresPlayerLimit", false)
		entry.Set("name", player.Name)
		if player.Xuid != nil && *player.Xuid != "" {
			entry.Set("xuid", *player.Xuid)
		}
		arr = append(arr, entry)
		return marshalPlayerList(arr), nil

	case "permissions":
		perm := ""
		if player.Permission != nil {
			perm = *player.Permission
		}
		if !slices.Contains(validPermissions, perm) {
			return "", &lip.Error{Code: lip.CodeInvalidArgument, Message: fmt.Sprintf("There is no permission %s.", perm)}
		}
		xuid := ""
		if player.Xuid != nil {
			xuid = *player.Xuid
		}
		arr, err := parsePlayerList(text)
		if err != nil {
			return "", err
		}
		for _, item := range arr {
			obj, ok := item.(*doc.Object)
			if !ok {
				continue
			}
			if xuid != "" && objectString(obj, "xuid") == xuid {
				obj.Set("permission", perm)
				return marshalPlayerList(arr), nil
			}
		}
		entry := doc.NewObject()
		entry.Set("permission", perm)
		if xuid != "" {
			entry.Set("xuid", xuid)
		} else if player.Name != "" {
			entry.Set("name", player.Name)
		}
		arr = append(arr, entry)
		return marshalPlayerList(arr), nil

	default:
		return "", &lip.Error{Code: lip.CodeInvalidArgument, Message: fmt.Sprintf("unknown player list %q", list)}
	}
}

// RemovePlayer removes the player named name from list ("allowlist" or
// "permissions") in JSON text and returns the updated JSON text.
func RemovePlayer(text, list, name string) (string, error) {
	if list != "allowlist" && list != "permissions" {
		return "", &lip.Error{Code: lip.CodeInvalidArgument, Message: fmt.Sprintf("unknown player list %q", list)}
	}
	arr, err := parsePlayerList(text)
	if err != nil {
		return "", err
	}
	out := make([]any, 0, len(arr))
	for _, item := range arr {
		obj, ok := item.(*doc.Object)
		if !ok {
			out = append(out, item)
			continue
		}
		switch list {
		case "allowlist":
			if objectString(obj, "name") == name || (name != "" && objectString(obj, "xuid") == name) {
				continue
			}
		case "permissions":
			if objectString(obj, "xuid") == name || objectString(obj, "name") == name {
				continue
			}
		}
		out = append(out, item)
	}
	return marshalPlayerList(out), nil
}

// stripJSONExtensions strips //, /* */ comments and trailing commas from JSONC text.
func stripJSONExtensions(data []byte) []byte {
	out := make([]byte, 0, len(data))
	inString := false
	escaped := false
	for i := 0; i < len(data); i++ {
		c := data[i]
		if inString {
			out = append(out, c)
			if escaped {
				escaped = false
			} else if c == '\\' {
				escaped = true
			} else if c == '"' {
				inString = false
			}
			continue
		}
		if c == '"' {
			inString = true
			out = append(out, c)
			continue
		}
		if c == '/' && i+1 < len(data) {
			if data[i+1] == '/' {
				i += 2
				for i < len(data) && data[i] != '\n' {
					i++
				}
				if i < len(data) {
					out = append(out, '\n')
				}
				continue
			}
			if data[i+1] == '*' {
				i += 2
				for i+1 < len(data) && !(data[i] == '*' && data[i+1] == '/') {
					if data[i] == '\n' {
						out = append(out, '\n')
					}
					i++
				}
				i++
				continue
			}
		}
		out = append(out, c)
	}
	// Remove trailing commas before ] or }.
	cleaned := make([]byte, 0, len(out))
	inString = false
	escaped = false
	for i := 0; i < len(out); i++ {
		c := out[i]
		if inString {
			cleaned = append(cleaned, c)
			if escaped {
				escaped = false
			} else if c == '\\' {
				escaped = true
			} else if c == '"' {
				inString = false
			}
			continue
		}
		if c == '"' {
			inString = true
			cleaned = append(cleaned, c)
			continue
		}
		if c == ',' {
			j := i + 1
			for j < len(out) && (out[j] == ' ' || out[j] == '\t' || out[j] == '\r' || out[j] == '\n') {
				j++
			}
			if j < len(out) && (out[j] == ']' || out[j] == '}') {
				continue
			}
		}
		cleaned = append(cleaned, c)
	}
	return cleaned
}

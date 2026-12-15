package httpclient

import "golang.org/x/sys/windows/registry"

// systemProxy is the manual proxy of the user's Internet settings, read
// once.
var systemProxy = cachedSystemProxy(func() *systemSettings {
	k, err := registry.OpenKey(registry.CURRENT_USER,
		`Software\Microsoft\Windows\CurrentVersion\Internet Settings`, registry.QUERY_VALUE)
	if err != nil {
		return nil
	}
	defer k.Close()
	enable, _, _ := k.GetIntegerValue("ProxyEnable")
	server, _, _ := k.GetStringValue("ProxyServer")
	override, _, _ := k.GetStringValue("ProxyOverride")
	return parseWinINet(uint32(enable), server, override)
})

package httpclient

import "os/exec"

// systemProxy is the proxy of the system's network settings, as
// "scutil --proxy" prints them, read once.
var systemProxy = cachedSystemProxy(func() *systemSettings {
	out, err := exec.Command("/usr/sbin/scutil", "--proxy").Output()
	if err != nil {
		return nil
	}
	return parseScutil(string(out))
})

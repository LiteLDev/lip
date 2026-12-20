// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.sources;

import java.net.URI;
import java.util.List;
import java.util.Map;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Host;

/** Git repository over HTTPS using Git protocol version 2 with User-Agent {@code git/2.0 (<appName>)} (protocol/lip-sdk.3.scd, "sources"). */
public final class GitRemote {
    public GitRemote(URI url, Host host, String githubProxy, ObjectCache cache) { throw new UnsupportedOperationException(); }

    public URI url() { throw new UnsupportedOperationException(); }

    public Host host() { throw new UnsupportedOperationException(); }

    public String githubProxy() { throw new UnsupportedOperationException(); }

    public ObjectCache cache() { throw new UnsupportedOperationException(); }

    public Map<String, String> listRefs(List<String> prefixes, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public List<String> listTree(String commit, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public Map<String, byte[]> fetchBlobs(String commit, List<String> paths, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }
}

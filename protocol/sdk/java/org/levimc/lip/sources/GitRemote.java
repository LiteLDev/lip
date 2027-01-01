// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.sources;

import java.net.URI;
import java.util.List;
import java.util.Map;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Host;

/** Git repository over HTTPS. */
public final class GitRemote {
    public GitRemote(URI url, Host host) { throw new UnsupportedOperationException(); }

    public URI url() { throw new UnsupportedOperationException(); }

    public Host host() { throw new UnsupportedOperationException(); }

    public Map<String, String> listRefs(List<String> prefixes, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }
}

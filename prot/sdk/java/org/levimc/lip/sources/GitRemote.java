// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.sources;

import java.util.List;
import java.util.Map;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Host;

/**
 * A git repository over HTTPS, Git protocol version 2 (prot/lip-sdk.3.scd, "sources": {@code GitRemote { url, host,
 * githubProxy }}), read with the transport of the host and the User-Agent {@code git/2.0 (<appName>)}, through the
 * GitHub proxy first when one is given ({@link GitRemoteClient}). A failure has the code
 * {@code ERR_PKG_TASK_CANCELLED} when {@code cancel} fired, {@code ERR_PKG_INVALID_ARGUMENT} for a path that the
 * commit does not have, and {@code ERR_PKG_OPERATION_FAILED} otherwise.
 */
public final class GitRemote {
    /** The repository at {@code url}, an https URL; {@code githubProxy} is a {@code github_proxy} value, null for none. */
    public GitRemote(String url, Host host, String githubProxy) { throw new UnsupportedOperationException(); }

    /** The URL of the repository. */
    public String url() { throw new UnsupportedOperationException(); }

    /** The host whose transport, name and reporter the requests use. */
    public Host host() { throw new UnsupportedOperationException(); }

    /** The GitHub proxy; null for none. */
    public String githubProxy() { throw new UnsupportedOperationException(); }

    /**
     * The refs whose names start with one of {@code prefixes} ({@code ls-refs}), each with the commit it names: the
     * commit of an annotated tag, not the tag.
     */
    public Map<String, String> listRefs(List<String> prefixes, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /** The paths of the files of the tree of {@code commit}: its regular files and links, in tree order. */
    public List<String> listTree(String commit, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /**
     * The contents of the files {@code paths} of the tree of {@code commit}, by path, in the order of {@code paths};
     * fails with {@code ERR_PKG_INVALID_ARGUMENT} for a path the tree does not have and with
     * {@code ERR_PKG_OPERATION_FAILED} when the remote does not send the contents of one.
     */
    public Map<String, byte[]> fetchBlobs(String commit, List<String> paths, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }
}

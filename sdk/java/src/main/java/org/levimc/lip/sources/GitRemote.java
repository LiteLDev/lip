package org.levimc.lip.sources;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InterruptedIOException;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Host;

/**
 * A git repository over HTTPS, Git protocol version 2 (lip-sdk(3), "sources": {@code GitRemote { url, host,
 * githubProxy }}), read with the transport of the host and the User-Agent {@code git/2.0 (<appName>)}, through the
 * GitHub proxy first when one is given ({@link GitRemoteClient}). A failure has the code
 * {@code ERR_PKG_TASK_CANCELLED} when {@code cancel} fired, {@code ERR_PKG_INVALID_ARGUMENT} for a path that the
 * commit does not have, and {@code ERR_PKG_OPERATION_FAILED} otherwise.
 */
public final class GitRemote {
    private final String url;
    private final Host host;
    private final String githubProxy;
    private final GitRemoteClient client;

    /** The repository at {@code url}, an https URL; {@code githubProxy} is a {@code github_proxy} value, null for none. */
    public GitRemote(String url, Host host, String githubProxy) {
        this.url = url;
        this.host = host;
        this.githubProxy = githubProxy;
        this.client = new GitRemoteClient(host.environment().transport(), githubProxy, null)
                .userAgent("git/2.0 (" + host.environment().appName() + ")")
                .reporter(host.reporter());
    }

    /** The URL of the repository. */
    public String url() {
        return url;
    }

    /** The host whose transport, name and reporter the requests use. */
    public Host host() {
        return host;
    }

    /** The GitHub proxy; null for none. */
    public String githubProxy() {
        return githubProxy;
    }

    /**
     * The refs whose names start with one of {@code prefixes} ({@code ls-refs}), each with the commit it names: the
     * commit of an annotated tag, not the tag.
     */
    public Map<String, String> listRefs(List<String> prefixes, Cancel cancel) throws LipException {
        checkCancel(cancel);
        try {
            Map<String, String> out = new LinkedHashMap<>();
            for (GitRemoteClient.Ref r : client.listRefs(url, prefixes, cancel)) {
                out.put(r.name(), r.peeledObjectId() != null ? r.peeledObjectId() : r.objectId());
            }
            return out;
        } catch (IOException e) {
            throw failure(e, cancel);
        }
    }

    /** The paths of the files of the tree of {@code commit}: its regular files and links, in tree order. */
    public List<String> listTree(String commit, Cancel cancel) throws LipException {
        checkCancel(cancel);
        try {
            List<String> out = new ArrayList<>();
            for (GitRemoteClient.TreeEntry e : client.listTree(url, commit, cancel)) out.add(e.path());
            return out;
        } catch (IOException e) {
            throw failure(e, cancel);
        }
    }

    /**
     * The contents of the files {@code paths} of the tree of {@code commit}, by path, in the order of {@code paths};
     * fails with {@code ERR_PKG_INVALID_ARGUMENT} for a path the tree does not have and with
     * {@code ERR_PKG_OPERATION_FAILED} when the remote does not send the contents of one.
     */
    public Map<String, byte[]> fetchBlobs(String commit, List<String> paths, Cancel cancel) throws LipException {
        checkCancel(cancel);
        try {
            Map<String, String> ids = new LinkedHashMap<>();
            for (GitRemoteClient.TreeEntry e : client.listTree(url, commit, cancel)) ids.put(e.path(), e.objectId());
            Map<String, List<String>> byId = new LinkedHashMap<>();
            for (String path : paths) {
                String id = ids.get(path);
                if (id == null) {
                    throw new LipException("ERR_PKG_INVALID_ARGUMENT", "the commit " + commit + " of " + url
                            + " has no file " + path);
                }
                byId.computeIfAbsent(id, k -> new ArrayList<>()).add(path);
            }
            Map<String, byte[]> blobs = new LinkedHashMap<>();
            client.fetchBlobs(url, byId.keySet(), (id, content) -> {
                ByteArrayOutputStream out = new ByteArrayOutputStream();
                byte[] buf = new byte[8192];
                for (int n; (n = content.read(buf)) > 0; ) out.write(buf, 0, n);
                byte[] data = out.toByteArray();
                for (String path : byId.get(id)) blobs.put(path, data);
            }, cancel);
            Map<String, byte[]> out = new LinkedHashMap<>();
            for (String path : paths) {
                byte[] data = blobs.get(path);
                if (data == null) {
                    throw new LipException("ERR_PKG_OPERATION_FAILED", url + " did not send the contents of " + path);
                }
                out.put(path, data);
            }
            return out;
        } catch (IOException e) {
            throw failure(e, cancel);
        }
    }

    private static void checkCancel(Cancel cancel) throws LipException {
        if (cancel != null && cancel.isCancelled()) {
            throw new LipException("ERR_PKG_TASK_CANCELLED", "the operation was cancelled");
        }
    }

    private LipException failure(IOException e, Cancel cancel) {
        if (e instanceof InterruptedIOException || cancel != null && cancel.isCancelled()) {
            return new LipException("ERR_PKG_TASK_CANCELLED", "the operation was cancelled", e);
        }
        return new LipException("ERR_PKG_OPERATION_FAILED", e.getMessage(), e);
    }
}

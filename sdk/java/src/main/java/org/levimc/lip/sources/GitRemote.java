package org.levimc.lip.sources;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InterruptedIOException;
import java.net.URI;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Host;

/** Git repository over HTTPS using Git protocol version 2 with User-Agent {@code git/2.0 (<appName>)} (protocol/lip-sdk.3.scd, "sources"). */
public final class GitRemote {
    private final URI url;
    private final Host host;
    private final String githubProxy;
    private final ObjectCache cache;
    private final GitRemoteClient client;

    public GitRemote(URI url, Host host, String githubProxy, ObjectCache cache) {
        if (url == null) throw new NullPointerException("url");
        if (host == null) throw new NullPointerException("host");
        this.url = url;
        this.host = host;
        this.githubProxy = githubProxy;
        this.cache = cache;
        this.client = new GitRemoteClient(host.environment().transport(), githubProxy, cache)
                .userAgent("git/2.0 (" + host.environment().appName() + ")")
                .reporter(host.reporter());
    }

    public URI url() {
        return url;
    }

    public Host host() {
        return host;
    }

    public String githubProxy() {
        return githubProxy;
    }

    public ObjectCache cache() {
        return cache;
    }

    public Map<String, String> listRefs(List<String> prefixes, Cancel cancel) throws LipException {
        checkCancel(cancel);
        try {
            Map<String, String> out = new LinkedHashMap<>();
            for (GitRemoteClient.Ref r : client.listRefs(url.toString(), prefixes, cancel)) {
                out.put(r.name(), r.peeledObjectId() != null ? r.peeledObjectId() : r.objectId());
            }
            return out;
        } catch (IOException e) {
            throw failure(e, cancel);
        }
    }

    public List<String> listTree(String commit, Cancel cancel) throws LipException {
        checkCancel(cancel);
        try {
            List<String> out = new ArrayList<>();
            for (GitRemoteClient.TreeEntry e : client.listTree(url.toString(), commit, cancel)) out.add(e.path());
            return out;
        } catch (IOException e) {
            throw failure(e, cancel);
        }
    }

    public Map<String, byte[]> fetchBlobs(String commit, List<String> paths, Cancel cancel) throws LipException {
        checkCancel(cancel);
        try {
            String repoUrl = url.toString();
            Map<String, String> ids = new LinkedHashMap<>();
            for (GitRemoteClient.TreeEntry e : client.listTree(repoUrl, commit, cancel)) ids.put(e.path(), e.objectId());
            Map<String, List<String>> byId = new LinkedHashMap<>();
            for (String path : paths) {
                String id = ids.get(path);
                if (id == null) {
                    throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, "the commit " + commit + " of " + repoUrl
                            + " has no file " + path);
                }
                byId.computeIfAbsent(id, k -> new ArrayList<>()).add(path);
            }
            Map<String, byte[]> blobs = new LinkedHashMap<>();
            client.fetchBlobs(repoUrl, byId.keySet(), (id, content) -> {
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
                    throw new LipException(ErrorCodes.ERR_PKG_OPERATION_FAILED, repoUrl + " did not send the contents of " + path);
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
            throw new LipException(ErrorCodes.ERR_PKG_TASK_CANCELLED, "the operation was cancelled");
        }
    }

    private LipException failure(IOException e, Cancel cancel) {
        if (e instanceof InterruptedIOException || cancel != null && cancel.isCancelled()) {
            return new LipException(ErrorCodes.ERR_PKG_TASK_CANCELLED, "the operation was cancelled", e);
        }
        return new LipException(ErrorCodes.ERR_PKG_OPERATION_FAILED, e.getMessage(), e);
    }
}

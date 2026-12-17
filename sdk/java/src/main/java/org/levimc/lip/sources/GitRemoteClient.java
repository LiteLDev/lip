package org.levimc.lip.sources;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.EOFException;
import java.io.IOException;
import java.io.InputStream;
import java.io.InterruptedIOException;
import java.nio.ByteBuffer;
import java.nio.charset.CharacterCodingException;
import java.nio.charset.CodingErrorAction;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collection;
import java.util.Collections;
import java.util.HashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;
import java.util.zip.DataFormatException;
import java.util.zip.Inflater;

import org.levimc.lip.Cancel;
import org.levimc.lip.host.Progress;
import org.levimc.lip.host.ProgressStage;
import org.levimc.lip.host.ProgressUnit;
import org.levimc.lip.host.Reporter;
import org.levimc.lip.internal.GithubProxyCore;
import org.levimc.lip.internal.HostInternals;

import okhttp3.Call;
import okhttp3.MediaType;
import okhttp3.OkHttpClient;
import okhttp3.Request;
import okhttp3.RequestBody;
import okhttp3.Response;
import okhttp3.ResponseBody;

/**
 * A client of the git smart HTTP protocol version 2 (read-only, upload-pack), for the repositories of packages
 * (lip-package(7)).
 * <p>
 * {@link #listTree} fetches one commit shallow and partial ({@code deepen 1}, {@code filter blob:none}), so that only
 * commits and trees are transferred; {@link #fetchBlobs} then fetches blobs by object id. A remote that does not
 * support both is not used, so a repository is never cloned in full. Packs are read as they arrive, with their
 * checksum and the ids of their objects checked.
 * <p>
 * Every call tries the GitHub proxy first (when one is given and the repository is a GitHub request, config.toml(5),
 * {@code github_proxy}) and then the original URL; nothing is retried otherwise. Every failure names what the client
 * was trying to do and with which server. The requests carry the User-Agent {@link #DEFAULT_USER_AGENT} unless
 * {@link #userAgent} gives another.
 * <p>
 * The file lists of commits and the blobs read are kept in an {@link ObjectCache} and read from it instead of the
 * remote. A client is safe for concurrent use.
 */
final class GitRemoteClient {
    /** The User-Agent of the requests of a client whose {@link #userAgent} is not set. */
    public static final String DEFAULT_USER_AGENT = "git/2.0 (lip)";

    /** A reference of a repository. */
    public static final class Ref {
        private final String name;

        /** Its full name, such as {@code refs/tags/v1.0.0}. */
        public String name() {
            return name;
        }

        private final String objectId;

        /** The object it points to. */
        public String objectId() {
            return objectId;
        }

        private final String peeledObjectId;

        /** For an annotated tag, the object that the tag points to; else null. */
        public String peeledObjectId() {
            return peeledObjectId;
        }

        public Ref(String name, String objectId, String peeledObjectId) {
            this.name = name;
            this.objectId = objectId;
            this.peeledObjectId = peeledObjectId;
        }
    }

    /** A file of the tree of a commit. */
    public static final class TreeEntry {
        private final String path;

        /** Its '/'-separated path relative to the root tree. */
        public String path() {
            return path;
        }

        private final int mode;

        /** The octal mode digits read as a decimal number, as git prints them: 100644, 100755 or 120000 (a link). */
        public int mode() {
            return mode;
        }

        private final String objectId;

        /** The object id of its blob. */
        public String objectId() {
            return objectId;
        }

        public TreeEntry(String path, int mode, String objectId) {
            this.path = path;
            this.mode = mode;
            this.objectId = objectId;
        }

        /** Whether it is a regular file (perhaps executable) rather than a link. */
        public boolean isRegularFile() {
            return mode == 100644 || mode == 100755;
        }
    }

    /** Receives a blob; {@code content} is readable only during the call. */
    public interface BlobConsumer {
        void accept(String objectId, InputStream content) throws IOException;
    }

    private static final int COMMIT = 1, TREE = 2, BLOB = 3, TAG = 4, OFS_DELTA = 6, REF_DELTA = 7;
    private static final String[] TYPE_NAMES = {null, "commit", "tree", "blob", "tag"};
    private static final byte[] FLUSH = {}, DELIM = {}, END = {};
    private static final MediaType REQUEST = MediaType.get("application/x-git-upload-pack-request");

    private final OkHttpClient http;
    private final String githubProxy;
    private final ObjectCache objects;
    private volatile String userAgent = DEFAULT_USER_AGENT;
    private volatile Reporter reporter = HostInternals.NOOP_REPORTER;
    /** The fetch capabilities of each URL of a repository (as sent, proxied or not). */
    private final Map<String, Caps> capabilities = new ConcurrentHashMap<>();

    /**
     * A client that sends its requests with {@code http}, through {@code githubProxy} (a {@code github_proxy} value;
     * null or "" for none), keeping objects in {@code objects} ({@link ObjectCache#shared} when null).
     */
    public GitRemoteClient(OkHttpClient http, String githubProxy, ObjectCache objects) {
        this.http = http.newBuilder().followRedirects(true).followSslRedirects(false).build();
        this.githubProxy = githubProxy == null ? "" : githubProxy;
        this.objects = objects == null ? ObjectCache.shared() : objects;
    }

    /** Sets the User-Agent of the requests, such as {@code git/2.0 (LeviLauncher)}; null or "" restores the default. */
    public GitRemoteClient userAgent(String userAgent) {
        this.userAgent = userAgent == null || userAgent.isEmpty() ? DEFAULT_USER_AGENT : userAgent;
        return this;
    }

    /** Sets where the progress of the packs received goes ({@link Progress.Stage#GIT_FETCH} in bytes). */
    public GitRemoteClient reporter(Reporter reporter) {
        this.reporter = reporter == null ? HostInternals.NOOP_REPORTER : reporter;
        return this;
    }

    /** The fetch capabilities that matter here. */
    private static final class Caps {
        final boolean filter, shallow;

        Caps(boolean filter, boolean shallow) {
            this.filter = filter;
            this.shallow = shallow;
        }
    }

    private interface Attempt<T> {
        T run(String base) throws IOException;
    }

    private interface Body<T> {
        T read(InputStream in) throws IOException;
    }

    // #region Operations

    /**
     * The references of the repository at {@code repoUrl} (an https URL, such as
     * {@code https://github.com/LiteLDev/LeviLamina.git}) whose names start with one of {@code refPrefixes}; an
     * annotated tag has its {@link Ref#peeledObjectId()}.
     */
    public List<Ref> listRefs(String repoUrl, List<String> refPrefixes, Cancel cancel) throws IOException {
        String repo = base(repoUrl);
        return withProxy(repo, "list the references", cancel, base -> {
            capabilities(base, cancel);
            List<String> args = new ArrayList<>();
            args.add("peel");
            for (String p : refPrefixes) args.add("ref-prefix " + p);
            return post(base, "ls-refs", args, cancel, in -> {
                List<Ref> refs = new ArrayList<>();
                for (byte[] line; (line = pkt(in)) != FLUSH; ) {
                    String[] f = text(line).split(" ");
                    if (f.length < 2 || !f[0].matches("[0-9a-f]{40}")) throw new IOException("bad ls-refs line '" + text(line) + "'");
                    String peeled = null;
                    for (int i = 2; i < f.length; i++) if (f[i].startsWith("peeled:")) peeled = f[i].substring(7);
                    refs.add(new Ref(f[1], f[0], peeled));
                }
                return refs;
            });
        });
    }

    /**
     * The files of the tree of {@code commitish} (the object id of a commit, or of a tag of one) of the repository at
     * {@code repoUrl}, without the content of any blob: its regular files and links, in tree order. Submodules are
     * left out.
     */
    public List<TreeEntry> listTree(String repoUrl, String commitish, Cancel cancel) throws IOException {
        String repo = base(repoUrl);
        List<TreeEntry> cached = objects.tree(repo, commitish);
        if (cached != null) return cached;
        Map<String, Obj> got = withProxy(repo, "list the files of " + commitish, cancel, base -> {
            Caps caps = capabilities(base, cancel);
            if (!caps.filter || !caps.shallow) throw new IOException("the server does not offer shallow and partial fetches");
            return fetch(base, repo, Collections.singletonList(commitish), true, cancel);
        });
        Obj o = got.get(commitish);
        for (int depth = 0; o != null && o.type == TAG && depth < 16; depth++) {
            String t = text(o.data);
            o = t.startsWith("object ") && t.length() >= 47 ? got.get(t.substring(7, 47)) : null;
        }
        if (o == null || o.type != COMMIT || !text(o.data).startsWith("tree ")) {
            throw new IOException("Cannot list the files of " + commitish + " of " + repo + ": it is not a commit");
        }
        List<TreeEntry> out = new ArrayList<>();
        walk(got, repo, text(o.data).substring(5, 45), "", out);
        objects.putTree(repo, commitish, new ArrayList<>(out));
        return Collections.unmodifiableList(out);
    }

    /**
     * Fetches the blobs {@code objectIds} of the repository at {@code repoUrl}, at once, and passes each to
     * {@code onBlob}, once per id, one after the other.
     */
    public void fetchBlobs(String repoUrl, Collection<String> objectIds, BlobConsumer onBlob, Cancel cancel) throws IOException {
        String repo = base(repoUrl);
        List<String> missing = new ArrayList<>();
        Map<String, byte[]> found = new HashMap<>();
        for (String id : new LinkedHashSet<>(objectIds)) {
            byte[] data = objects.blob(repo, id);
            if (data != null) found.put(id, data);
            else missing.add(id);
        }
        if (!missing.isEmpty()) {
            Map<String, Obj> got = withProxy(repo, "fetch " + missing.size() + " files", cancel, base -> {
                capabilities(base, cancel);
                return fetch(base, repo, missing, false, cancel);
            });
            for (String id : missing) {
                Obj o = got.get(id);
                if (o == null || o.type != BLOB) throw new IOException("Cannot fetch the files of " + repo + ": the server did not send the blob " + id);
                objects.putBlob(repo, id, o.data);
                found.put(id, o.data);
            }
        }
        for (String id : new LinkedHashSet<>(objectIds)) {
            check(cancel);
            onBlob.accept(id, new ByteArrayInputStream(found.get(id)));
        }
    }

    // #endregion

    // #region Transport

    private static String base(String repoUrl) throws IOException {
        String u = repoUrl == null ? "" : repoUrl;
        while (u.endsWith("/")) u = u.substring(0, u.length() - 1);
        if (!u.toLowerCase(Locale.ROOT).startsWith("https://")) throw new IOException("'" + repoUrl + "' is not an https URL");
        return u;
    }

    private static void check(Cancel cancel) throws InterruptedIOException {
        if (cancel != null && cancel.isCancelled()) throw new InterruptedIOException("cancelled");
    }

    /** Runs {@code attempt} through the GitHub proxy, then directly. */
    private <T> T withProxy(String repo, String what, Cancel cancel, Attempt<T> attempt) throws IOException {
        String via = GithubProxyCore.rewrite(githubProxy, repo);
        List<String> bases = via == null ? Collections.singletonList(repo) : Arrays.asList(via, repo);
        IOException failure = null;
        for (String b : bases) {
            check(cancel);
            try {
                return attempt.run(b);
            } catch (IOException e) {
                check(cancel);
                String server = b.equals(repo) ? repo : "the GitHub proxy " + GithubProxyCore.describe(githubProxy, true);
                IOException f = new IOException("Cannot " + what + " of " + repo + " from " + server + ": " + e.getMessage(), e);
                if (failure != null) f.addSuppressed(failure); // the failure through the proxy
                failure = f;
            }
        }
        throw failure;
    }

    /** Sends {@code request} and reads a successful response's body. */
    private <T> T send(Request request, Cancel cancel, Body<T> body) throws IOException {
        check(cancel);
        Call call = http.newCall(request.newBuilder().header("User-Agent", userAgent).build());
        Cancel.Handle handle = cancel == null ? null : cancel.onCancel(call::cancel);
        try (Response r = call.execute()) {
            ResponseBody b = r.body();
            if (!r.isSuccessful() || b == null) throw new IOException("HTTP " + r.code() + " from " + r.request().url());
            return body.read(b.byteStream());
        } catch (IOException e) {
            check(cancel);
            throw e;
        } finally {
            if (handle != null) handle.close();
        }
    }

    /** Reads the capability advertisement of {@code base}, once per client. */
    private Caps capabilities(String base, Cancel cancel) throws IOException {
        Caps known = capabilities.get(base);
        if (known != null) return known;
        Request req = new Request.Builder().url(base + "/info/refs?service=git-upload-pack").header("Git-Protocol", "version=2").build();
        Caps caps = send(req, cancel, in -> {
            byte[] line = pkt(in);
            if (line != FLUSH && text(line).startsWith("# service=")) {
                while (pkt(in) != FLUSH) {
                    // the service announcement
                }
                line = pkt(in);
            }
            if (line == FLUSH || !text(line).equals("version 2")) throw new IOException("the server does not speak git protocol version 2");
            boolean filter = false, shallow = false;
            for (byte[] cap; (cap = pkt(in)) != FLUSH; ) {
                String c = text(cap);
                if (c.startsWith("fetch=")) {
                    List<String> features = Arrays.asList(c.substring(6).split(" "));
                    filter = features.contains("filter");
                    shallow = features.contains("shallow");
                }
            }
            return new Caps(filter, shallow);
        });
        capabilities.put(base, caps);
        return caps;
    }

    /** Fetches {@code ids}: a commit with its trees ({@code commit}), or blobs; returns the objects by id. */
    private Map<String, Obj> fetch(String base, String repo, List<String> ids, boolean commit, Cancel cancel) throws IOException {
        List<String> args = new ArrayList<>(Arrays.asList("no-progress", "ofs-delta"));
        if (commit) {
            args.add("deepen 1");
            args.add("filter blob:none");
        }
        for (String id : ids) args.add("want " + id);
        args.add("done");
        return post(base, "fetch", args, cancel, in -> {
            for (byte[] line; (line = pkt(in)) != FLUSH; ) {
                if (line == DELIM || line == END) continue;
                String section = text(line);
                if (section.equals("packfile")) return readPack(new Sideband(in), repo, cancel);
                while ((line = pkt(in)) != DELIM && line != FLUSH) {
                    if (line == END) throw new IOException("the fetch response ended early");
                }
                if (line == FLUSH) break;
            }
            throw new IOException("the fetch response has no packfile");
        });
    }

    /** Sends one protocol v2 command; {@code response} reads the response as it arrives. */
    private <T> T post(String base, String command, List<String> args, Cancel cancel, Body<T> response) throws IOException {
        ByteArrayOutputStream body = new ByteArrayOutputStream();
        writePkt(body, "command=" + command + "\n");
        body.write("0001".getBytes(StandardCharsets.US_ASCII), 0, 4);
        for (String a : args) writePkt(body, a + "\n");
        body.write("0000".getBytes(StandardCharsets.US_ASCII), 0, 4);
        Request req = new Request.Builder().url(base + "/git-upload-pack").header("Git-Protocol", "version=2")
                .header("Accept", "application/x-git-upload-pack-result").post(RequestBody.create(body.toByteArray(), REQUEST)).build();
        return send(req, cancel, response);
    }

    // #endregion

    // #region Protocol

    private static final class Obj {
        final int type;
        final byte[] data;

        Obj(int type, byte[] data) {
            this.type = type;
            this.data = data;
        }
    }

    private static void walk(Map<String, Obj> objects, String repo, String tree, String prefix, List<TreeEntry> out) throws IOException {
        Obj t = objects.get(tree);
        if (t == null || t.type != TREE) throw new IOException("The server of " + repo + " did not send the tree " + tree);
        byte[] d = t.data;
        for (int p = 0; p < d.length; ) {
            int sp = indexOf(d, (byte) ' ', p), nul = indexOf(d, (byte) 0, sp);
            if (sp < 0 || nul < 0 || nul + 21 > d.length) throw new IOException("A tree of " + repo + " is damaged");
            String mode = text(Arrays.copyOfRange(d, p, sp)), name = utf8(Arrays.copyOfRange(d, sp + 1, nul), repo);
            String id = hex(d, nul + 1, 20);
            p = nul + 21;
            if (name.isEmpty() || name.equals(".") || name.equals("..") || name.indexOf('/') >= 0 || name.indexOf('\\') >= 0) {
                throw new IOException("'" + prefix + name + "' of " + repo + " is not a valid name");
            }
            if (prefix.length() + name.length() > 4096) throw new IOException("A path of " + repo + " is too long");
            switch (mode) {
                case "40000":
                    walk(objects, repo, id, prefix + name + "/", out);
                    break;
                case "100644":
                case "100755":
                case "120000":
                    out.add(new TreeEntry(prefix + name, Integer.parseInt(mode), id));
                    break;
                default:
                    break; // a submodule (160000)
            }
        }
    }

    private static void writePkt(ByteArrayOutputStream out, String s) {
        byte[] b = s.getBytes(StandardCharsets.UTF_8);
        out.write(String.format(Locale.ROOT, "%04x", b.length + 4).getBytes(StandardCharsets.US_ASCII), 0, 4);
        out.write(b, 0, b.length);
    }

    /** One pkt-line: its payload, or FLUSH, DELIM or END. */
    private static byte[] pkt(InputStream in) throws IOException {
        byte[] len = readN(in, 4);
        int n;
        try {
            n = Integer.parseInt(text(len), 16);
        } catch (NumberFormatException e) {
            throw new IOException("not a git pkt-line response");
        }
        if (n == 0) return FLUSH;
        if (n == 1) return DELIM;
        if (n == 2) return END;
        if (n < 4) throw new IOException("bad pkt-line length");
        byte[] payload = readN(in, n - 4);
        if (payload.length > 4 && text(Arrays.copyOf(payload, 4)).equals("ERR ")) throw new IOException("git server: " + text(payload));
        return payload;
    }

    private static byte[] readN(InputStream in, int n) throws IOException {
        byte[] b = new byte[n];
        for (int p = 0, r; p < n; p += r) if ((r = in.read(b, p, n - p)) < 0) throw new EOFException("the git response ended early");
        return b;
    }

    /** The data of side-band channel 1 of the packfile section; channel 3 is an error. */
    private static final class Sideband extends InputStream {
        private final InputStream in;
        private byte[] cur = {};
        private int p;
        private boolean done;

        Sideband(InputStream in) {
            this.in = in;
        }

        @Override
        public int read() throws IOException {
            byte[] one = new byte[1];
            return read(one, 0, 1) < 0 ? -1 : one[0] & 0xff;
        }

        @Override
        public int read(byte[] b, int off, int len) throws IOException {
            while (p == cur.length) {
                if (done) return -1;
                byte[] line = pkt(in);
                if (line == FLUSH || line == END) {
                    done = true;
                } else if (line.length > 0 && line[0] == 1) {
                    cur = line;
                    p = 1;
                } else if (line.length > 0 && line[0] == 3) {
                    throw new IOException("git server: " + text(Arrays.copyOfRange(line, 1, line.length)));
                }
            }
            int n = Math.min(len, cur.length - p);
            System.arraycopy(cur, p, b, off, n);
            p += n;
            return n;
        }

    }

    /** Reads a pack (version 2 or 3) with its SHA-1 trailer checked; returns its objects by id. */
    private Map<String, Obj> readPack(InputStream raw, String repo, Cancel cancel) throws IOException {
        PackInput in = new PackInput(raw);
        byte[] head = in.bytes(12);
        if (!text(Arrays.copyOf(head, 4)).equals("PACK") || head[7] != 2 && head[7] != 3) throw new IOException("not a git pack");
        long count = (head[8] & 0xffL) << 24 | (head[9] & 0xff) << 16 | (head[10] & 0xff) << 8 | head[11] & 0xff;
        Map<Long, Obj> byOffset = new HashMap<>();
        Map<String, Obj> byId = new HashMap<>();
        List<Object[]> deltas = new ArrayList<>(); // {offset, base offset or base id, delta}
        String bar = "git:" + repo;
        long reported = 0;
        for (long i = 0; i < count; i++) {
            long offset = in.offset;
            int c = in.read(), type = c >> 4 & 7;
            long size = c & 15;
            for (int shift = 4; (c & 0x80) != 0; shift += 7) size |= (long) ((c = in.read()) & 0x7f) << shift;
            Object base = null;
            if (type == OFS_DELTA) {
                c = in.read();
                long back = c & 0x7f;
                while ((c & 0x80) != 0) back = (back + 1) << 7 | (c = in.read()) & 0x7f;
                base = offset - back;
            } else if (type == REF_DELTA) {
                base = hex(in.bytes(20), 0, 20);
            } else if (type < COMMIT || type > TAG) {
                throw new IOException("bad object type " + type + " in the pack");
            }
            byte[] data = in.inflate(size);
            if (base != null) {
                deltas.add(new Object[] {offset, base, data});
            } else {
                Obj o = new Obj(type, data);
                byOffset.put(offset, o);
                byId.put(id(o), o);
            }
            if (in.offset - reported >= 256 * 1024) {
                check(cancel);
                reporter.progress(new Progress(bar, ProgressStage.GIT_FETCH, repo, ProgressUnit.OBJECTS, reported = in.offset, 0, false));
            }
        }
        byte[] digest = in.sha1.digest(), trailer = in.bytes(20);
        if (!Arrays.equals(digest, trailer)) throw new IOException("the pack's checksum does not match");
        reporter.progress(new Progress(bar, ProgressStage.GIT_FETCH, repo, ProgressUnit.OBJECTS, in.offset, in.offset, true));
        for (boolean progress = true; progress && !deltas.isEmpty(); ) {
            progress = false;
            for (int i = 0; i < deltas.size(); i++) {
                Object[] d = deltas.get(i);
                Obj b = d[1] instanceof Long ? byOffset.get(d[1]) : byId.get(d[1]);
                if (b == null) continue;
                Obj o = new Obj(b.type, applyDelta(b.data, (byte[]) d[2]));
                byOffset.put((Long) d[0], o);
                byId.put(id(o), o);
                deltas.remove(i--);
                progress = true;
            }
        }
        if (!deltas.isEmpty()) throw new IOException("the pack has deltas without a base");
        return byId;
    }

    /** The bytes of a pack as they are read: offset, running SHA-1, and zlib streams of known size. */
    private static final class PackInput {
        final InputStream in;
        final MessageDigest sha1;
        final byte[] buf = new byte[65536];
        int pos, lim;
        long offset;

        PackInput(InputStream in) {
            this.in = in;
            sha1 = sha1();
        }

        private void fill() throws IOException {
            if (pos < lim) return;
            pos = 0;
            lim = Math.max(0, in.read(buf, 0, buf.length));
            if (lim == 0) throw new EOFException("the pack ended early");
        }

        private void consume(int n) {
            sha1.update(buf, pos, n);
            pos += n;
            offset += n;
        }

        int read() throws IOException {
            fill();
            int b = buf[pos] & 0xff;
            consume(1);
            return b;
        }

        byte[] bytes(int n) throws IOException {
            byte[] out = new byte[n];
            for (int p = 0; p < n; ) {
                fill();
                int k = Math.min(n - p, lim - pos);
                System.arraycopy(buf, pos, out, p, k);
                consume(k);
                p += k;
            }
            return out;
        }

        /** Inflates one zlib stream that must give exactly {@code size} bytes; the output grows as it is inflated. */
        byte[] inflate(long size) throws IOException {
            if (size > Integer.MAX_VALUE - 16) throw new IOException("an object of the pack is too large");
            ByteArrayOutputStream out = new ByteArrayOutputStream((int) Math.min(size, 65536));
            byte[] chunk = new byte[65536];
            Inflater inf = new Inflater();
            try {
                for (boolean first = true; !inf.finished(); first = false) {
                    if (inf.needsInput()) {
                        if (!first) consume(lim - pos);
                        fill();
                        inf.setInput(buf, pos, lim - pos);
                    }
                    out.write(chunk, 0, inf.inflate(chunk));
                    if (out.size() > size || inf.needsDictionary()) throw new IOException("an object of the pack is damaged");
                }
                consume(lim - pos - inf.getRemaining());
                if (out.size() != size) throw new IOException("an object of the pack has the wrong size");
                return out.toByteArray();
            } catch (DataFormatException e) {
                throw new IOException("an object of the pack is damaged", e);
            } finally {
                inf.end();
            }
        }
    }

    /** Applies a git delta to {@code base}. */
    static byte[] applyDelta(byte[] base, byte[] delta) throws IOException {
        int[] p = {0};
        long srcSize = varint(delta, p), dstSize = varint(delta, p);
        if (srcSize != base.length || dstSize > Integer.MAX_VALUE) throw new IOException("a delta does not fit its base");
        ByteArrayOutputStream out = new ByteArrayOutputStream((int) Math.min(dstSize, base.length + delta.length));
        try {
            while (p[0] < delta.length) {
                int op = delta[p[0]++] & 0xff;
                if ((op & 0x80) != 0) {
                    long off = 0, len = 0;
                    for (int i = 0; i < 4; i++) if ((op & 1 << i) != 0) off |= (delta[p[0]++] & 0xffL) << 8 * i;
                    for (int i = 0; i < 3; i++) if ((op & 0x10 << i) != 0) len |= (delta[p[0]++] & 0xffL) << 8 * i;
                    if (len == 0) len = 0x10000;
                    if (off + len > base.length) throw new IOException("a delta copies beyond its base");
                    out.write(base, (int) off, (int) len);
                } else if (op != 0) {
                    out.write(delta, p[0], op);
                    p[0] += op;
                } else {
                    throw new IOException("a delta has a bad instruction");
                }
                if (out.size() > dstSize) throw new IOException("a delta gives the wrong size");
            }
        } catch (IndexOutOfBoundsException e) {
            throw new IOException("a delta is damaged");
        }
        if (out.size() != dstSize) throw new IOException("a delta gives the wrong size");
        return out.toByteArray();
    }

    private static long varint(byte[] b, int[] p) throws IOException {
        long v = 0;
        for (int shift = 0, c = 0x80; (c & 0x80) != 0; shift += 7) {
            if (p[0] >= b.length || shift > 56) throw new IOException("a delta is damaged");
            c = b[p[0]++] & 0xff;
            v |= (long) (c & 0x7f) << shift;
        }
        return v;
    }

    private static String id(Obj o) {
        MessageDigest d = sha1();
        d.update((TYPE_NAMES[o.type] + " " + o.data.length + "\0").getBytes(StandardCharsets.US_ASCII));
        byte[] digest = d.digest(o.data);
        return hex(digest, 0, digest.length);
    }

    private static MessageDigest sha1() {
        try {
            return MessageDigest.getInstance("SHA-1");
        } catch (NoSuchAlgorithmException e) {
            throw new IllegalStateException(e);
        }
    }

    private static String hex(byte[] b, int off, int len) {
        StringBuilder s = new StringBuilder(len * 2);
        for (int i = off; i < off + len; i++) s.append(Character.forDigit(b[i] >> 4 & 15, 16)).append(Character.forDigit(b[i] & 15, 16));
        return s.toString();
    }

    private static int indexOf(byte[] b, byte v, int from) {
        if (from < 0) return -1;
        for (int i = from; i < b.length; i++) if (b[i] == v) return i;
        return -1;
    }

    private static String utf8(byte[] b, String repo) throws IOException {
        try {
            return StandardCharsets.UTF_8.newDecoder().onMalformedInput(CodingErrorAction.REPORT)
                    .onUnmappableCharacter(CodingErrorAction.REPORT).decode(ByteBuffer.wrap(b)).toString();
        } catch (CharacterCodingException e) {
            throw new IOException("A name in a tree of " + repo + " is not UTF-8");
        }
    }

    /** A pkt-line payload as text, without its trailing LF. */
    private static String text(byte[] b) {
        String s = new String(b, StandardCharsets.UTF_8);
        return s.endsWith("\n") ? s.substring(0, s.length() - 1) : s;
    }

    // #endregion
}

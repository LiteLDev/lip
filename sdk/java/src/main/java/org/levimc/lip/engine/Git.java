package org.levimc.lip.engine;

import org.levimc.lip.host.ProgressStage;
import org.levimc.lip.host.ProgressUnit;
import org.levimc.lip.internal.toml.TextFormats;

import java.io.ByteArrayOutputStream;
import java.io.EOFException;
import java.io.IOException;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collection;
import java.util.Collections;
import java.util.HashMap;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.concurrent.ConcurrentHashMap;
import java.util.zip.DataFormatException;
import java.util.zip.Inflater;

import okhttp3.MediaType;
import okhttp3.Request;
import okhttp3.RequestBody;
import okio.ByteString;

/**
 * A git smart HTTP protocol version 2 client (enough for package 2.1): {@code ls-refs} of branches
 * and tags with annotated tags peeled, and the git archive of one commit, fetched shallow
 * ({@code deepen 1}) and, when the server supports it, without blobs ({@code filter blob:none}); the
 * blobs of the files read are fetched later. Packs are read as they arrive (OFS and REF deltas).
 */
final class Git {
    private static final int COMMIT = 1, TREE = 2, BLOB = 3, TAG = 4, OFS_DELTA = 6, REF_DELTA = 7;
    private static final String[] TYPE_NAMES = {null, "commit", "tree", "blob", "tag"};
    private static final byte[] FLUSH = {}, DELIM = {}, END = {};
    private static final MediaType REQUEST = MediaType.get("application/x-git-upload-pack-request");

    /** A branch or tag: its full name ({@code refs/tags/v1.0.0}) and the commit it points to (peeled). */
    static final class Ref {
        final String name, commit;

        Ref(String name, String commit) {
            this.name = name;
            this.commit = commit;
        }
    }

    static final class Obj {
        final int type;
        final byte[] data;

        Obj(int type, byte[] data) {
            this.type = type;
            this.data = data;
        }
    }

    private static final Parallel.Flights<Map<String, String>> TREES = new Parallel.Flights<>();
    private static final Parallel.Flights<Map<String, Obj>> BLOBS = new Parallel.Flights<>();
    private static final int BATCH = 512;

    private final Http http;
    /** Whether a repository URL (as sent, proxied or not) supports {@code filter}. */
    private final Map<String, Boolean> filter;

    Git(Http http) {
        this.http = http;
        this.filter = http.memo.filter;
    }

    static String url(String repo) {
        return "https://" + repo + ".git";
    }

    private static String treeKey(String repo, String commit) {
        return "tree " + Resolver.key(repo) + " " + commit;
    }

    private static String blobKey(String repo, String id) {
        return "blob " + Resolver.key(repo) + " " + id;
    }

    /** The branches and tags of the remote repository {@code repo} (a module path). */
    List<Ref> lsRefs(String repo) throws PackageException {
        return lsRefs(repo, Arrays.asList("refs/heads/", "refs/tags/"));
    }

    /**
     * The branches and tags of {@code repo} whose names start with one of {@code prefixes} (each below
     * {@code refs/heads/} or {@code refs/tags/}); the server may send others, which are left out.
     */
    List<Ref> lsRefs(String repo, List<String> prefixes) throws PackageException {
        List<String> args = new ArrayList<>();
        args.add("peel");
        for (String p : prefixes) args.add("ref-prefix " + p);
        return http.withProxy(url(repo), base -> command(base, f -> post(base, "ls-refs", args, (in, length) -> {
            List<Ref> refs = new ArrayList<>();
            for (byte[] line; (line = pkt(in)) != FLUSH; ) {
                String[] f2 = text(line).split(" ");
                if (f2.length < 2 || !f2[0].matches("[0-9a-f]{40}")) throw new IOException("bad ls-refs line '" + text(line) + "'");
                String commit = f2[0];
                for (int i = 2; i < f2.length; i++) if (f2[i].startsWith("peeled:")) commit = f2[i].substring(7);
                boolean wanted = false;
                for (String p : prefixes) wanted |= f2[1].startsWith(p);
                if (wanted && (f2[1].startsWith("refs/heads/") || f2[1].startsWith("refs/tags/"))) refs.add(new Ref(f2[1], commit));
            }
            return refs;
        })));
    }

    private interface Command<T> {
        T run(boolean filter) throws IOException, PackageException;
    }

    /**
     * Sends a command assuming a server with protocol version 2 and partial fetches. When that fails, other than by
     * a timeout or an unreachable server, the capabilities are read and the command is sent as they allow.
     */
    private <T> T command(String base, Command<T> c) throws IOException, PackageException {
        Boolean known = filter.get(base);
        if (known != null) return c.run(known);
        try {
            return c.run(true);
        } catch (IOException e) {
            PackageException.checkCancel(http.cancel);
            if (Http.unreachable(e)) throw e;
            return c.run(capabilities(base));
        }
    }

    /**
     * The git archive of {@code commit} of {@code repo}; one whose tree breaks package 1 is INVALID_PACKAGE.
     * A blob is held from its fetch until the archive is closed.
     */
    Archive archive(String repo, String commit, String pkg) throws PackageException {
        Map<String, Storage.Blob> blobs = new ConcurrentHashMap<>(); // sent with the commit by a server without filter
        String key = treeKey(repo, commit);
        Map<String, String> files = ObjectStore.get(key);
        if (files == null) {
            files = TREES.run(key + " " + http.route(), http.cancel, shared -> {
                Map<String, String> known = ObjectStore.get(key);
                if (known != null) return known;
                Map<String, Obj> got = new Git(http.with(shared)).fetch(repo, Arrays.asList(commit), true, pkg);
                Obj c = got.get(commit);
                if (c == null || c.type != COMMIT || !text(c.data).startsWith("tree ") || c.data.length < 45) {
                    throw new PackageException(PackageException.Kind.INVALID_PACKAGE, null, commit + " of " + repo + " is not a commit");
                }
                Map<String, String> tree = new LinkedHashMap<>();
                walk(got, repo, text(c.data).substring(5, 45), "", tree);
                long size = 64;
                for (Map.Entry<String, String> e : tree.entrySet()) {
                    size += 2L * e.getKey().length() + 200;
                    Obj o = got.get(e.getValue());
                    if (o != null && o.type == BLOB && !blobs.containsKey(e.getValue())) {
                        ObjectStore.put(blobKey(repo, e.getValue()), o.data, o.data.length);
                        blobs.put(e.getValue(), http.memo.storage.keep(o.data));
                    }
                }
                Map<String, String> fixed = Collections.unmodifiableMap(tree);
                ObjectStore.put(key, fixed, size);
                return fixed;
            });
        }
        return new GitArchive(repo, pkg, files, blobs);
    }

    /** The files of one commit. */
    final class GitArchive extends Archive {
        final String repo, pkg;
        private final Map<String, String> files;
        private final Map<String, Storage.Blob> blobs;
        private final List<String> paths;

        GitArchive(String repo, String pkg, Map<String, String> files, Map<String, Storage.Blob> blobs) {
            this.repo = repo;
            this.pkg = pkg;
            this.files = files;
            this.blobs = blobs;
            this.paths = Collections.unmodifiableList(new ArrayList<>(files.keySet()));
        }

        @Override
        List<String> files() {
            return paths;
        }

        @Override
        boolean concurrentReads() {
            return true;
        }

        private Storage.Blob blob(String id) {
            Storage.Blob b = blobs.get(id);
            if (b != null) return b;
            byte[] data = ObjectStore.get(blobKey(repo, id));
            if (data == null) return null;
            blobs.put(id, b = http.memo.storage.keep(data));
            return b;
        }

        /** Adds the blobs of {@code wanted} that have to be fetched to {@code ids}. */
        void missing(Collection<String> wanted, Set<String> ids) {
            for (String p : wanted) {
                String id = files.get(p);
                if (id != null && blob(id) == null) ids.add(id);
            }
        }

        void take(Map<String, Obj> got) {
            for (String id : files.values()) {
                Obj o = got.get(id);
                if (o != null && o.type == BLOB && !blobs.containsKey(id)) blobs.put(id, http.memo.storage.keep(o.data));
            }
        }

        @Override
        void prefetch(Collection<String> wanted) throws PackageException {
            Set<String> ids = new LinkedHashSet<>();
            missing(wanted, ids);
            if (!ids.isEmpty()) take(blobs(repo, new ArrayList<>(ids), pkg));
        }

        @Override
        long size(String path) {
            String id = files.get(path);
            Storage.Blob b = id == null ? null : blobs.get(id);
            return b == null ? -1 : b.size();
        }

        @Override
        Bytes window(String path) {
            String id = files.get(path);
            Storage.Blob b = id == null ? null : blobs.get(id);
            return b == null ? null : b.bytes();
        }

        @Override
        InputStream open(String path) throws IOException, PackageException {
            String id = files.get(path);
            if (id == null) throw new IOException("the server did not send " + path);
            Storage.Blob b = blob(id);
            if (b == null) {
                prefetch(Arrays.asList(path));
                b = blob(id);
            }
            if (b == null) throw new IOException("the server did not send " + path);
            return b.open();
        }

        @Override
        public void close() {
            blobs.clear();
        }
    }

    /** Fetches the blobs that the archives want, in one request per repository. */
    void prefetch(Map<GitArchive, ? extends Collection<String>> wanted) throws PackageException {
        Map<String, Set<String>> ids = new LinkedHashMap<>();
        Map<String, List<GitArchive>> byRepo = new LinkedHashMap<>();
        for (Map.Entry<GitArchive, ? extends Collection<String>> e : wanted.entrySet()) {
            String k = Resolver.key(e.getKey().repo);
            Set<String> s = ids.get(k);
            if (s == null) {
                ids.put(k, s = new LinkedHashSet<>());
                byRepo.put(k, new ArrayList<>());
            }
            byRepo.get(k).add(e.getKey());
            e.getKey().missing(e.getValue(), s);
        }
        List<Parallel.Task> tasks = new ArrayList<>();
        for (Map.Entry<String, Set<String>> e : ids.entrySet()) {
            if (e.getValue().isEmpty()) continue;
            List<GitArchive> archives = byRepo.get(e.getKey());
            tasks.add(() -> {
                Map<String, Obj> got = blobs(archives.get(0).repo, new ArrayList<>(e.getValue()), archives.get(0).pkg);
                for (GitArchive a : archives) a.take(got);
            });
        }
        Parallel.each(tasks, http.cancel);
    }

    private Map<String, Obj> blobs(String repo, List<String> ids, String pkg) throws PackageException {
        Map<String, Obj> all = new HashMap<>();
        for (int i = 0; i < ids.size(); i += BATCH) {
            List<String> batch = new ArrayList<>(ids.subList(i, Math.min(ids.size(), i + BATCH)));
            List<String> sorted = new ArrayList<>(batch);
            Collections.sort(sorted);
            String key = Resolver.key(repo) + " " + http.route() + " " + String.join(",", sorted);
            all.putAll(BLOBS.run(key, http.cancel, shared -> {
                Map<String, Obj> got = new Git(http.with(shared)).fetch(repo, batch, false, pkg);
                for (String id : batch) {
                    Obj o = got.get(id);
                    if (o != null && o.type == BLOB) ObjectStore.put(blobKey(repo, id), o.data, o.data.length);
                }
                return got;
            }));
        }
        return all;
    }

    private static void walk(Map<String, Obj> objects, String repo, String tree, String prefix, Map<String, String> out) throws PackageException {
        Obj t = objects.get(tree);
        if (t == null || t.type != TREE) {
            throw new PackageException(PackageException.Kind.NETWORK, null, "The server of " + repo + " did not send the tree " + tree);
        }
        byte[] d = t.data;
        for (int p = 0; p < d.length; ) {
            int sp = indexOf(d, (byte) ' ', p), nul = indexOf(d, (byte) 0, sp);
            if (sp < 0 || nul < 0 || nul + 21 > d.length) throw Archive.invalid(repo, "a tree is damaged");
            String mode = text(Arrays.copyOfRange(d, p, sp)), name;
            try {
                name = TextFormats.utf8(Arrays.copyOfRange(d, sp + 1, nul));
            } catch (IllegalArgumentException e) {
                throw Archive.invalid(repo, "a name in " + prefix + " is not UTF-8");
            }
            String id = ByteString.of(d, nul + 1, 20).hex();
            p = nul + 21;
            if (name.isEmpty() || name.equals(".") || name.equals("..") || name.indexOf('/') >= 0 || name.indexOf('\\') >= 0) {
                throw Archive.invalid(repo, "'" + prefix + name + "' is not a valid name");
            }
            if (mode.equals("40000") && prefix.length() + name.length() > 4096) throw Archive.invalid(repo, "a path is too long");
            if (mode.equals("40000")) walk(objects, repo, id, prefix + name + "/", out);
            else if (mode.equals("100644") || mode.equals("100755")) out.put(prefix + name, id);
        }
    }

    /** Fetches {@code ids}: a commit with its trees ({@code commit}), or blobs; returns the objects by id. */
    private Map<String, Obj> fetch(String repo, List<String> ids, boolean commit, String pkg) throws PackageException {
        return http.withProxy(url(repo), base -> command(base, partial -> {
            List<String> args = new ArrayList<>(Arrays.asList("no-progress", "ofs-delta"));
            if (commit) {
                args.add("deepen 1");
                if (partial) args.add("filter blob:none");
            }
            for (String id : ids) args.add("want " + id);
            args.add("done");
            Map<String, Obj> got = post(base, "fetch", args, (in, length) -> {
                for (byte[] line; (line = pkt(in)) != FLUSH; ) {
                    if (line == DELIM || line == END) continue;
                    String section = text(line);
                    if (section.equals("packfile")) return readPack(new Sideband(in), "git:" + repo, pkg);
                    while ((line = pkt(in)) != DELIM && line != FLUSH) {
                        if (line == END) throw new IOException("the fetch response ended early");
                    }
                    if (line == FLUSH) break;
                }
                throw new IOException("the fetch response has no packfile");
            });
            if (commit && partial && !filter.containsKey(base)) {
                // A server that sends blobs all the same ignores the filter.
                for (Obj o : got.values()) {
                    if (o.type == BLOB) {
                        filter.put(base, false);
                        break;
                    }
                }
            }
            return got;
        }));
    }

    /** Reads the capability advertisement of {@code base}; returns whether {@code fetch} supports {@code filter}. */
    private boolean capabilities(String base) throws IOException, PackageException {
        Boolean known = filter.get(base);
        if (known != null) return known;
        Request req = new Request.Builder().url(base + "/info/refs?service=git-upload-pack").header("Git-Protocol", "version=2").build();
        boolean f = http.send(req, (in, length) -> {
            byte[] line = pkt(in);
            if (line != FLUSH && text(line).startsWith("# service=")) {
                while (pkt(in) != FLUSH) {
                    // the service announcement
                }
                line = pkt(in);
            }
            if (line == FLUSH || !text(line).equals("version 2")) throw new IOException("the server does not speak git protocol version 2");
            boolean hasFilter = false;
            for (byte[] cap; (cap = pkt(in)) != FLUSH; ) {
                String c = text(cap);
                if (c.startsWith("fetch=") && Arrays.asList(c.substring(6).split(" ")).contains("filter")) hasFilter = true;
            }
            return hasFilter;
        });
        filter.put(base, f);
        return f;
    }

    /** Sends one protocol v2 command; {@code response} reads the response as it arrives (a pack is never buffered whole). */
    private <T> T post(String base, String command, List<String> args, Http.Body<T> response) throws IOException, PackageException {
        ByteArrayOutputStream body = new ByteArrayOutputStream();
        writePkt(body, "command=" + command + "\n");
        body.write("0001".getBytes(StandardCharsets.US_ASCII));
        for (String a : args) writePkt(body, a + "\n");
        body.write("0000".getBytes(StandardCharsets.US_ASCII));
        Request req = new Request.Builder().url(base + "/git-upload-pack").header("Git-Protocol", "version=2")
                .header("Accept", "application/x-git-upload-pack-result").post(RequestBody.create(body.toByteArray(), REQUEST)).build();
        return http.send(req, response);
    }

    private static void writePkt(ByteArrayOutputStream out, String s) {
        byte[] b = s.getBytes(StandardCharsets.UTF_8);
        out.write(String.format("%04x", b.length + 4).getBytes(StandardCharsets.US_ASCII), 0, 4);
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
    Map<String, Obj> readPack(InputStream raw, String bar, String pkg) throws IOException, PackageException {
        PackInput in = new PackInput(raw);
        byte[] head = in.bytes(12);
        if (!text(Arrays.copyOf(head, 4)).equals("PACK") || head[7] != 2 && head[7] != 3) throw new IOException("not a git pack");
        long count = (head[8] & 0xffL) << 24 | (head[9] & 0xff) << 16 | (head[10] & 0xff) << 8 | head[11] & 0xff;
        try {
            return readObjects(in, count, bar, pkg);
        } catch (IOException | PackageException | RuntimeException e) {
            if (in.reported > 0) Http.progress(http.listener, bar, ProgressStage.GIT_FETCH, pkg, ProgressUnit.OBJECTS, in.offset, 0, true);
            throw e;
        }
    }

    private Map<String, Obj> readObjects(PackInput in, long count, String bar, String pkg) throws IOException, PackageException {
        Map<Long, Obj> byOffset = new HashMap<>();
        Map<String, Obj> byId = new HashMap<>();
        List<Object[]> deltas = new ArrayList<>(); // {offset, base offset or base id, delta}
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
                base = ByteString.of(in.bytes(20)).hex();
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
            if (in.offset - in.reported >= 256 * 1024) {
                PackageException.checkCancel(http.cancel);
                Http.progress(http.listener, bar, ProgressStage.GIT_FETCH, pkg, ProgressUnit.OBJECTS, in.reported = in.offset, 0, false);
            }
        }
        byte[] digest = in.sha1.digest(), trailer = in.bytes(20);
        if (!Arrays.equals(digest, trailer)) throw new IOException("the pack's checksum does not match");
        Http.progress(http.listener, bar, ProgressStage.GIT_FETCH, pkg, ProgressUnit.OBJECTS, in.offset, in.offset, true);
        in.reported = 0;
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
        long offset, reported;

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

        /**
         * Inflates one zlib stream that must give exactly {@code size} bytes. The output grows as it is
         * inflated, so a forged size cannot make it allocate more than the data gives.
         */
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
        return ByteString.of(d.digest(o.data)).hex();
    }

    private static MessageDigest sha1() {
        try {
            return MessageDigest.getInstance("SHA-1");
        } catch (NoSuchAlgorithmException e) {
            throw new IllegalStateException(e);
        }
    }

    private static int indexOf(byte[] b, byte v, int from) {
        if (from < 0) return -1;
        for (int i = from; i < b.length; i++) if (b[i] == v) return i;
        return -1;
    }

    /** A pkt-line payload as text, without its trailing LF. */
    private static String text(byte[] b) {
        String s = new String(b, StandardCharsets.UTF_8);
        return s.endsWith("\n") ? s.substring(0, s.length() - 1) : s;
    }
}

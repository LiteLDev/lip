package org.levimc.lip.internal.engine;

import org.levimc.lip.Cancel;
import org.levimc.lip.Progress;
import org.levimc.lip.ProgressStage;
import org.levimc.lip.ProgressUnit;
import org.levimc.lip.Reporter;

import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.InterruptedIOException;
import java.io.OutputStream;
import java.io.RandomAccessFile;
import java.net.ConnectException;
import java.net.NoRouteToHostException;
import java.net.SocketTimeoutException;
import java.net.UnknownHostException;
import java.nio.ByteBuffer;
import java.nio.channels.FileChannel;
import java.nio.file.Files;
import java.nio.file.StandardCopyOption;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.Date;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.UUID;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.Semaphore;

import okhttp3.Call;
import okhttp3.HttpUrl;
import okhttp3.OkHttpClient;
import okhttp3.Request;
import okhttp3.Response;
import okio.ByteString;

/**
 * HTTPS for one operation: GETs following redirects to https only, the {@code github_proxy} with a
 * direct fallback (userspace 2), cancellation, and the cache's {@code http-<H>} entries (userspace 3).
 */
final class Http {
    interface Attempt<T> {
        T run(String url) throws IOException, PackageException;
    }

    interface Body<T> {
        T read(InputStream in, long length) throws IOException, PackageException;
    }

    private interface Answer<T> {
        T read(Response r) throws IOException, PackageException;
    }

    /** Downloads of this size and more are split when the server serves ranges. */
    static volatile long segmentThreshold = 16L * 1024 * 1024;
    static volatile long retryBackoff = 250;
    private static final int MAX_SEGMENTS = 4, MAX_RETRIES = 2;
    private static final long MAX_RETRY_AFTER = 10000;
    /** The connections that split downloads of the process open beyond their first. */
    private static final Semaphore EXTRA_CONNECTIONS = new Semaphore(12);
    private static final Parallel.Flights<Void> DOWNLOADS = new Parallel.Flights<>();

    /** What one operation knows, shared with the downloads it started for others too. */
    private static final class Scope {
        final Set<String> preferDirect = Collections.newSetFromMap(new ConcurrentHashMap<String, Boolean>());
        final Map<String, byte[]> documents = new ConcurrentHashMap<>();
        volatile boolean proxyDown;
    }

    final Cancel cancel;
    final Reporter listener;
    private final OkHttpClient client;
    private final File cacheDir;
    private final String proxy;
    private final Scope scope;
    /** The memo of the operation that this serves. */
    final Memo memo;

    /** {@code githubProxy} is the URI that GitHub requests are sent through, or null. */
    Http(OkHttpClient client, File cacheDir, String githubProxy, Cancel cancel, Reporter listener) {
        this.client = client.newBuilder().followRedirects(true).followSslRedirects(false).build();
        this.cacheDir = cacheDir;
        this.proxy = githubProxy == null || githubProxy.isEmpty() ? null : githubProxy;
        this.cancel = cancel == null ? new Cancel() : cancel;
        this.listener = listener;
        this.scope = new Scope();
        this.memo = new Memo(cacheDir);
    }

    private Http(Http of, Cancel cancel, Reporter listener) {
        this.client = of.client;
        this.cacheDir = of.cacheDir;
        this.proxy = of.proxy;
        this.cancel = cancel;
        this.listener = listener;
        this.scope = of.scope;
        this.memo = of.memo;
    }

    /** The same operation under another cancellation. */
    Http with(Cancel cancel) {
        return new Http(this, cancel, listener);
    }

    /** Names what a download of this operation may be shared with. */
    String route() {
        return proxy == null ? "" : proxy;
    }

    /** Reports a progress; a negative {@code total} is unknown (0). */
    static void progress(Reporter r, String id, ProgressStage stage, String pkg, ProgressUnit unit, long current, long total,
                         boolean done) {
        r.progress(new Progress(id, stage, pkg, unit, current, Math.max(total, 0), done));
    }

    /** The cache directory (lip-userspace(7), "Cache"). */
    File cacheDir() {
        return cacheDir;
    }

    /** Endings of a {@code github_proxy} value that it is read without (lip's GithubProxy). */
    private static final String[] PROXY_ENDINGS = {"/https://github.com", "/github.com"};

    /**
     * Whether {@code url} is a GitHub request (config.toml(5) {@code github_proxy}): an https URL whose host is
     * github.com, or ends with .github.com or .githubusercontent.com.
     */
    static boolean isGithub(HttpUrl u) {
        if (u == null || !u.isHttps()) return false;
        String host = u.host().toLowerCase(java.util.Locale.ROOT);
        return host.equals("github.com") || host.endsWith(".github.com") || host.endsWith(".githubusercontent.com");
    }

    /** What a request URL is appended to: {@code proxy} without a trailing "/" and an ending of PROXY_ENDINGS, then "/". */
    static String prefix(String proxy) {
        String value = proxy.endsWith("/") ? proxy.substring(0, proxy.length() - 1) : proxy;
        for (String ending : PROXY_ENDINGS) {
            if (value.regionMatches(true, value.length() - ending.length(), ending, 0, ending.length())) {
                value = value.substring(0, value.length() - ending.length());
                break;
            }
        }
        return value + "/";
    }

    /**
     * The URL of a GitHub request through {@code proxy} (lip's GithubProxy.Rewrite): the proxy's prefix followed by
     * the whole original URL; null when no proxy applies.
     */
    static String proxied(String proxy, String url) {
        if (proxy == null || proxy.isEmpty() || !isGithub(HttpUrl.parse(url))) return null;
        String out = prefix(proxy) + url;
        return out.equals(url) ? null : out;
    }

    /** Runs {@code attempt} using the last working route for the host, with the other route as fallback. */
    <T> T withProxy(String url, Attempt<T> attempt) throws PackageException {
        String via = proxied(proxy, url);
        String host = via == null ? "" : HttpUrl.get(url).host();
        List<String> urls = via == null || scope.proxyDown ? Collections.singletonList(url)
                : scope.preferDirect.contains(host) ? Arrays.asList(url, via) : Arrays.asList(via, url);
        PackageException failure = null;
        for (String u : urls) {
            PackageException.checkCancel(cancel);
            try {
                T result = attempt.run(u);
                if (via != null) {
                    if (u.equals(url)) scope.preferDirect.add(host);
                    else scope.preferDirect.remove(host);
                }
                return result;
            } catch (IOException e) {
                PackageException.checkCancel(cancel);
                // config.toml(5): later requests of the operation skip a proxy that cannot be reached.
                if (u.equals(via) && unreachable(e)) scope.proxyDown = true;
                failure = new PackageException(PackageException.Kind.NETWORK, null, "Cannot get " + u + ": " + e.getMessage(), e);
            } catch (PackageException e) {
                PackageException.checkCancel(cancel);
                failure = e;
            }
            if (urls.size() > 1 && u.equals(urls.get(0))) {
                listener.warning(failure.getMessage()
                        + (u.equals(via) ? "; trying GitHub directly" : "; trying the GitHub proxy"));
            }
        }
        throw failure;
    }

    static boolean timedOut(Throwable e) {
        for (int i = 0; e != null && i < 10; i++, e = e.getCause()) {
            if (e instanceof SocketTimeoutException) return true;
            if (e instanceof InterruptedIOException && e.getMessage() != null
                    && e.getMessage().toLowerCase(java.util.Locale.ROOT).contains("time")) return true;
        }
        return false;
    }

    static boolean unreachable(Throwable e) {
        if (timedOut(e)) return true;
        for (int i = 0; e != null && i < 10; i++, e = e.getCause()) {
            if (e instanceof ConnectException || e instanceof UnknownHostException || e instanceof NoRouteToHostException
                    || e instanceof javax.net.ssl.SSLHandshakeException) return true;
        }
        return false;
    }

    /** Whether {@code url} is on the server of the proxy, which may be an http URL (config.toml(5), {@code github_proxy}). */
    private boolean toProxy(HttpUrl url) {
        HttpUrl p = proxy == null ? null : HttpUrl.parse(proxy);
        return p != null && p.scheme().equals(url.scheme()) && p.host().equals(url.host()) && p.port() == url.port();
    }

    /** Sends {@code request} and reads a successful response's body (a redirect to http is not followed, so it fails). */
    <T> T send(Request request, Body<T> body) throws IOException, PackageException {
        PackageException.checkCancel(cancel);
        if (!request.url().isHttps() && !toProxy(request.url())) throw new IOException(request.url() + " is not an https URL");
        return exchange(request, r -> {
            if (!r.isSuccessful()) throw new IOException("HTTP " + r.code() + " from " + r.request().url());
            return body.read(r.body().byteStream(), r.body().contentLength());
        });
    }

    /** Sends {@code request}, again a few times when the server answers 429 or 503. */
    private <T> T exchange(Request request, Answer<T> answer) throws IOException, PackageException {
        long backoff = retryBackoff;
        for (int attempt = 0; ; attempt++, backoff *= 2) {
            PackageException.checkCancel(cancel);
            Call call = client.newCall(request);
            long delay;
            try (Cancel.Handle ignored = cancel.onCancel(call::cancel); Response r = call.execute()) {
                delay = (r.code() == 429 || r.code() == 503) && attempt < MAX_RETRIES ? retryDelay(r, backoff) : -1;
                if (delay < 0) return answer.read(r);
            } catch (IOException e) {
                PackageException.checkCancel(cancel);
                throw e;
            }
            Parallel.sleep(delay, cancel);
        }
    }

    /** How long to wait before sending again; -1 when the server asks for longer than is waited. */
    private static long retryDelay(Response r, long backoff) {
        String after = r.header("Retry-After");
        if (after == null || after.trim().isEmpty()) return backoff;
        after = after.trim();
        long delay;
        if (after.matches("[0-9]+")) {
            if (after.length() > 9) return -1;
            delay = Long.parseLong(after) * 1000;
        } else {
            Date at = r.headers().getDate("Retry-After");
            if (at == null) return backoff;
            delay = Math.max(0, at.getTime() - System.currentTimeMillis());
        }
        return delay > MAX_RETRY_AFTER ? -1 : delay;
    }

    /**
     * The body of {@code url} (a list of game builds, read whole); null when the server answers 404 (no such file).
     * Any other failure is {@code NETWORK}.
     */
    byte[] getOrNull(String url) throws PackageException {
        byte[] known = scope.documents.get(url);
        if (known != null) return known;
        byte[] body = withProxy(url, u -> exchange(new Request.Builder().url(u).build(), r -> {
            if (r.code() == 404) return null;
            if (!r.isSuccessful()) throw new IOException("HTTP " + r.code() + " from " + r.request().url());
            if (!r.request().url().isHttps()) throw new IOException(r.request().url() + " is not an https URL");
            return r.body().bytes();
        }));
        if (body != null) scope.documents.put(url, body);
        return body;
    }

    /** The cache entry name of {@code url}: {@code http-} and the SHA-256 of the URL without its fragment. */
    static String entryName(String url) {
        int hash = url.indexOf('#');
        return "http-" + ByteString.encodeUtf8(hash < 0 ? url : url.substring(0, hash)).sha256().hex();
    }

    /**
     * The ZIP archive downloaded from {@code url}, through the cache: a cached entry is used unless
     * {@code fresh}, and one that is not a ZIP archive is deleted and downloaded again. A body that is
     * not a ZIP archive is {@code INVALID_PACKAGE} and is not cached. {@code pkg} labels the progress.
     */
    Archive zip(String url, boolean fresh, String pkg) throws PackageException {
        File entry = new File(cacheDir, entryName(url));
        if (!fresh && entry.isFile()) {
            try {
                return Archive.zip(entry);
            } catch (PackageException e) {
                listener.warning("Deleting the damaged cache entry of " + url);
                if (!entry.delete() && entry.exists()) throw new PackageException(PackageException.Kind.IO, "Cannot delete " + entry);
            }
        }
        if (!url.startsWith("https://")) {
            throw new PackageException(PackageException.Kind.NETWORK, null, "'" + url + "' is not an https URL");
        }
        DOWNLOADS.run(entry.getAbsolutePath() + "\n" + route(), cancel, shared -> {
            if (!fresh && entry.isFile()) return null;
            with(shared).download(url, entry, fresh, pkg);
            return null;
        });
        return Archive.zip(entry);
    }

    private void download(String url, File entry, boolean fresh, String pkg) throws PackageException {
        withProxy(url, u -> {
            File tmp = new File(cacheDir, UUID.randomUUID() + ".tmp");
            try {
                if (!cacheDir.isDirectory() && !cacheDir.mkdirs() && !cacheDir.isDirectory()) throw new IOException("cannot create " + cacheDir);
                fetch(u, tmp, url, pkg);
                Archive.zip(tmp).close();
                try {
                    Files.move(tmp.toPath(), entry.toPath(), StandardCopyOption.REPLACE_EXISTING, StandardCopyOption.ATOMIC_MOVE);
                } catch (IOException e) {
                    // Windows does not replace a file that another reader holds open.
                    if (fresh || !entry.isFile()) throw e;
                }
                return null;
            } finally {
                Files.deleteIfExists(tmp.toPath());
            }
        });
    }

    private static final class NoSegments extends IOException {
        NoSegments(String why) {
            super(why);
        }
    }

    private void fetch(String u, File tmp, String url, String pkg) throws IOException, PackageException {
        Request request = new Request.Builder().url(u).build();
        if (!request.url().isHttps() && !toProxy(request.url())) throw new IOException(request.url() + " is not an https URL");
        try {
            exchange(request, r -> {
                if (!r.isSuccessful()) throw new IOException("HTTP " + r.code() + " from " + r.request().url());
                long length = r.body().contentLength();
                int extra = extraConnections(r, length);
                if (extra == 0) return copy(r.body().byteStream(), tmp, length, url, pkg);
                try {
                    segments(r, tmp, length, extra + 1, url, pkg);
                } finally {
                    EXTRA_CONNECTIONS.release(extra);
                }
                return null;
            });
        } catch (NoSegments e) {
            send(request, (in, length) -> copy(in, tmp, length, url, pkg));
        }
    }

    private static int extraConnections(Response r, long length) {
        if (r.code() != 200 || length < segmentThreshold || length < 2) return 0;
        String ranges = r.header("Accept-Ranges");
        if (ranges == null || !ranges.trim().equalsIgnoreCase("bytes")) return 0;
        if (r.header("Content-Encoding") != null) return 0;
        Response net = r.networkResponse();
        if (net != null && net.header("Content-Encoding") != null) return 0;
        int parts = (int) Math.min(MAX_SEGMENTS, Math.max(2, length / Math.max(1, segmentThreshold / 16)));
        int taken = 0;
        while (taken < parts - 1 && EXTRA_CONNECTIONS.tryAcquire()) taken++;
        return taken;
    }

    /** Writes the body in {@code parts} segments at their offsets; the first is read from {@code r}. */
    private void segments(Response r, File to, long length, int parts, String url, String pkg) throws IOException, PackageException {
        String id = "download:" + url;
        progress(listener, id, ProgressStage.DOWNLOAD, pkg, ProgressUnit.BYTES, 0, length, false);
        String etag = r.header("ETag");
        String validator = etag != null && !etag.startsWith("W/") ? etag : r.header("Last-Modified");
        HttpUrl target = r.request().url();
        Cancel stop = new Cancel();
        Http part = with(stop);
        long[] done = new long[2];
        boolean ok = false;
        try (Cancel.Handle ignored = cancel.onCancel(stop::cancel); RandomAccessFile file = new RandomAccessFile(to, "rw")) {
            file.setLength(length);
            FileChannel ch = file.getChannel();
            List<Parallel.Task> tasks = new ArrayList<>();
            IOException[] failure = new IOException[1];
            long step = length / parts;
            for (int i = 0; i < parts; i++) {
                long from = i * step, until = i == parts - 1 ? length : from + step;
                boolean first = i == 0;
                tasks.add(() -> {
                    Segment s = new Segment(ch, from, until, n -> {
                        synchronized (done) {
                            done[0] += n;
                            if (done[0] - done[1] >= 256 * 1024) {
                                done[1] = done[0];
                                progress(listener, id, ProgressStage.DOWNLOAD, pkg, ProgressUnit.BYTES, done[0], length, false);
                            }
                        }
                    });
                    try {
                        if (first) {
                            s.fill(r.body().byteStream());
                        } else {
                            Request.Builder b = new Request.Builder().url(target).header("Range", "bytes=" + from + "-" + (until - 1))
                                    .header("Accept-Encoding", "identity");
                            if (validator != null) b.header("If-Range", validator);
                            String want = "bytes " + from + "-" + (until - 1) + "/" + length;
                            part.exchange(b.build(), a -> {
                                String got = a.header("Content-Range");
                                if (a.code() != 206 || got == null || !got.trim().equalsIgnoreCase(want)) {
                                    throw new NoSegments("HTTP " + a.code() + " for a range of " + url);
                                }
                                s.fill(a.body().byteStream());
                                return null;
                            });
                        }
                    } catch (IOException e) {
                        synchronized (failure) {
                            if (failure[0] == null) failure[0] = e;
                        }
                        stop.cancel();
                    }
                });
            }
            Exception[] failures = Parallel.all(tasks, null);
            PackageException.checkCancel(cancel);
            if (failure[0] != null) throw new NoSegments(String.valueOf(failure[0].getMessage()));
            for (Exception e : failures) if (e != null) throw new NoSegments(String.valueOf(e.getMessage()));
            ok = true;
        } finally {
            progress(listener, id, ProgressStage.DOWNLOAD, pkg, ProgressUnit.BYTES, ok ? length : done[0], length, true);
        }
    }

    private interface Counter {
        void add(int n);
    }

    private static final class Segment {
        final FileChannel ch;
        long at;
        final long until;
        final Counter counter;

        Segment(FileChannel ch, long at, long until, Counter counter) {
            this.ch = ch;
            this.at = at;
            this.until = until;
            this.counter = counter;
        }

        void fill(InputStream in) throws IOException {
            byte[] buf = new byte[65536];
            while (at < until) {
                int n = in.read(buf, 0, (int) Math.min(buf.length, until - at));
                if (n < 0) throw new IOException("a segment of the download was cut off");
                ByteBuffer b = ByteBuffer.wrap(buf, 0, n);
                while (b.hasRemaining()) at += ch.write(b, at);
                counter.add(n);
            }
        }
    }

    private Void copy(InputStream in, File to, long length, String url, String pkg) throws IOException, PackageException {
        String id = "download:" + url;
        long n = 0, reported = 0;
        boolean ok = false;
        progress(listener, id, ProgressStage.DOWNLOAD, pkg, ProgressUnit.BYTES, 0, length, false);
        try {
            try (OutputStream out = new FileOutputStream(to)) {
                byte[] buf = new byte[65536];
                for (int r; (r = in.read(buf)) > 0; ) {
                    out.write(buf, 0, r);
                    n += r;
                    if (n - reported >= 256 * 1024) {
                        PackageException.checkCancel(cancel);
                        progress(listener, id, ProgressStage.DOWNLOAD, pkg, ProgressUnit.BYTES, reported = n, length, false);
                    }
                }
            }
            if (length >= 0 && n != length) throw new IOException("the download of " + url + " was cut off");
            ok = true;
        } finally {
            progress(listener, id, ProgressStage.DOWNLOAD, pkg, ProgressUnit.BYTES, n, ok ? n : length, true);
        }
        return null;
    }
}

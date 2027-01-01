package org.levimc.lip.internal.sources;

import java.io.ByteArrayOutputStream;
import java.io.EOFException;
import java.io.IOException;
import java.io.InputStream;
import java.io.InterruptedIOException;
import java.net.URI;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;

import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.internal.GithubProxyCore;

import okhttp3.Call;
import okhttp3.MediaType;
import okhttp3.OkHttpClient;
import okhttp3.Request;
import okhttp3.RequestBody;
import okhttp3.Response;
import okhttp3.ResponseBody;

/**
 * A client of the git smart HTTP protocol version 2 that lists the references of repositories; the engine has its own
 * ({@code internal.engine.Git}), which shares its caches.
 * <p>
 * Every call tries the GitHub proxy first (when one is given and the repository is a GitHub request, config.toml(5),
 * {@code github_proxy}) and then the original URL; nothing is retried otherwise. Every failure names what the client
 * was trying to do and with which server. A client is safe for concurrent use.
 */
public final class GitRemoteClient {
    private static final byte[] FLUSH = {}, DELIM = {}, END = {};
    private static final MediaType REQUEST = MediaType.get("application/x-git-upload-pack-request");

    private final OkHttpClient http;
    private final String githubProxy;
    private final String userAgent;

    /**
     * A client that sends its requests with {@code http} and the User-Agent {@code userAgent}, through
     * {@code githubProxy} (a {@code github_proxy} value; "" for none).
     */
    public GitRemoteClient(OkHttpClient http, String githubProxy, String userAgent) {
        this.http = http.newBuilder().followRedirects(true).followSslRedirects(false).build();
        this.githubProxy = githubProxy;
        this.userAgent = userAgent;
    }

    private interface Attempt<T> {
        T run(String base) throws IOException;
    }

    private interface Body<T> {
        T read(InputStream in) throws IOException;
    }

    /**
     * The references of the repository at {@code url}, an https URL such as
     * {@code https://github.com/LiteLDev/LeviLamina.git}, whose names start with one of {@code prefixes}, each with the
     * object it points to, an annotated tag peeled.
     */
    public Map<String, String> listRefs(URI url, List<String> prefixes, Cancel cancel) throws LipException {
        try {
            check(cancel);
            String repo = base(url.toString());
            return withProxy(repo, "list the references", cancel, base -> {
                requireVersion2(base, cancel);
                List<String> args = new ArrayList<>();
                args.add("peel");
                for (String p : prefixes) args.add("ref-prefix " + p);
                return post(base, "ls-refs", args, cancel, in -> refs(in, prefixes));
            });
        } catch (IOException e) {
            if (e instanceof InterruptedIOException || cancel != null && cancel.isCancelled()) {
                throw new LipException(ErrorCodes.ERR_PKG_TASK_CANCELLED, "the operation was cancelled", e);
            }
            throw new LipException(ErrorCodes.ERR_PKG_OPERATION_FAILED, e.getMessage(), e);
        }
    }

    /** Reads an ls-refs response; the server may send refs that were not asked for, which are left out. */
    private static Map<String, String> refs(InputStream in, List<String> prefixes) throws IOException {
        Map<String, String> refs = new LinkedHashMap<>();
        for (byte[] line; (line = pkt(in)) != FLUSH; ) {
            String[] f = text(line).split(" ");
            if (f.length < 2 || !f[0].matches("[0-9a-f]{40}")) throw new IOException("bad ls-refs line '" + text(line) + "'");
            String id = f[0];
            for (int i = 2; i < f.length; i++) if (f[i].startsWith("peeled:")) id = f[i].substring(7);
            for (String p : prefixes) if (f[1].startsWith(p)) refs.put(f[1], id);
        }
        return refs;
    }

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
                String server = b.equals(repo) ? repo : "the GitHub proxy " + GithubProxyCore.describe(githubProxy);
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

    /** Reads the capability advertisement of {@code base}, and fails unless it is of version 2. */
    private void requireVersion2(String base, Cancel cancel) throws IOException {
        Request req = new Request.Builder().url(base + "/info/refs?service=git-upload-pack").header("Git-Protocol", "version=2").build();
        send(req, cancel, in -> {
            byte[] line = pkt(in);
            if (line != FLUSH && text(line).startsWith("# service=")) {
                while (pkt(in) != FLUSH) {
                    // the service announcement
                }
                line = pkt(in);
            }
            if (line == FLUSH || !text(line).equals("version 2")) throw new IOException("the server does not speak git protocol version 2");
            while (pkt(in) != FLUSH) {
                // a capability
            }
            return null;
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

    /** A pkt-line payload as text, without its trailing LF. */
    private static String text(byte[] b) {
        String s = new String(b, StandardCharsets.UTF_8);
        return s.endsWith("\n") ? s.substring(0, s.length() - 1) : s;
    }

    // #endregion
}

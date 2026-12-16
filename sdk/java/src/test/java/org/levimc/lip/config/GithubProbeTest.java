package org.levimc.lip.config;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;
import static org.junit.Assert.fail;

import org.junit.Test;
import org.levimc.lip.engine.Cancel;

import java.io.IOException;
import java.io.InterruptedIOException;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;

import okhttp3.Interceptor;
import okhttp3.OkHttpClient;
import okhttp3.Protocol;
import okhttp3.Response;
import okhttp3.ResponseBody;

/** The reachability check of GitHub (lip-tui(1), "GitHub reachability"); the cases of the C# SDK. */
public class GithubProbeTest {
    private final List<String> sent = Collections.synchronizedList(new ArrayList<String>());

    private GithubProbe probe(Interceptor answer, long timeoutMillis) {
        OkHttpClient http = new OkHttpClient.Builder().addInterceptor(chain -> {
            sent.add(chain.request().url() + " " + chain.request().header("User-Agent"));
            return answer.intercept(chain);
        }).build();
        return new GithubProbe(http, "lip-test", timeoutMillis);
    }

    private static Interceptor status(int code) {
        return chain -> new Response.Builder().request(chain.request()).protocol(Protocol.HTTP_1_1).code(code).message("")
                .body(ResponseBody.create(new byte[0], null)).build();
    }

    @Test
    public void status200Succeeds() throws Exception {
        assertNull(probe(status(200), 10_000).check(null, null));
        assertEquals(Collections.singletonList(GithubProbe.PROBE_URL + " lip-test"), sent);
    }

    @Test
    public void throughAProxySendsTheRequestToTheProxyOnly() throws Exception {
        assertNull(probe(status(204), 10_000).check("https://proxy.example/gh/", null));
        assertEquals(Collections.singletonList("https://proxy.example/gh/https://github.com/LiteLDev/lip.git/info/refs"
                + "?service=git-upload-pack lip-test"), sent);
    }

    @Test
    public void aProxyThatIsNoHttpUrlFailsWithoutARequest() throws Exception {
        String failure = probe(status(200), 10_000).check("socks5://127.0.0.1:1080", null);
        assertTrue(failure, failure.contains("is not an http:// or https:// URL"));
        assertTrue(sent.isEmpty());
    }

    @Test
    public void aProxyThatNamesNoProxyIsNotCheckedDirectly() throws Exception {
        String failure = probe(status(200), 10_000).check("https://github.com", null);
        assertTrue(failure, failure.contains("names no GitHub proxy"));
        assertTrue(sent.isEmpty());
    }

    @Test
    public void statusOtherThan2xxFails() throws Exception {
        for (int code : new int[] {404, 502}) {
            String failure = probe(status(code), 10_000).check(null, null);
            assertTrue(failure, failure.contains("HTTP status " + code));
        }
    }

    @Test
    public void connectionFailsWithTheReason() throws Exception {
        String failure = probe(chain -> {
            throw new IOException("connection refused");
        }, 10_000).check(null, null);
        assertTrue(failure, failure.contains("connection refused"));
    }

    private static final Interceptor HANG = chain -> {
        while (!chain.call().isCanceled()) {
            try {
                Thread.sleep(5);
            } catch (InterruptedException e) {
                throw new InterruptedIOException();
            }
        }
        throw new IOException("Canceled");
    };

    @Test
    public void noAnswerInTimeFailsAfterTheTimeout() throws Exception {
        String failure = probe(HANG, 50).check(null, null);
        assertTrue(failure, failure.startsWith("No answer from GitHub within "));
    }

    @Test
    public void cancellingThrows() throws Exception {
        Cancel cancel = new Cancel();
        new Thread(() -> {
            try {
                Thread.sleep(50);
            } catch (InterruptedException ignored) {
                // cancel at once
            }
            cancel.cancel();
        }).start();
        try {
            probe(HANG, 10_000).check(null, cancel);
            fail();
        } catch (InterruptedIOException expected) {
            // cancelled
        }
    }
}

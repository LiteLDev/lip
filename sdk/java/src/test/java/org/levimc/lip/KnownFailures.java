package org.levimc.lip;

import static org.junit.Assert.fail;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.ArrayList;
import java.util.Collection;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.TreeSet;

/**
 * The conformance cases that the Java SDK is known to fail, listed in {@code conformance-known-failures.txt} of the
 * project: one case id per line, {@code <fixture>:<case>}, followed by {@code #} and a short reason; blank lines and
 * lines that start with {@code #} are comments. The build sets the system property {@code lip.knownFailures} to the
 * file.
 * <p>
 * The list may only shrink: a fixture's test fails when a case that is not listed fails, when a listed case passes,
 * and when a listed case is not a case of the fixture.
 */
public final class KnownFailures {
    private KnownFailures() {
    }

    public static File file() {
        String p = System.getProperty("lip.knownFailures");
        return new File(p != null && !p.isEmpty() ? p : "conformance-known-failures.txt");
    }

    /** The listed case ids of {@code fixture}, with their reasons. */
    public static Map<String, String> listed(String fixture) {
        Map<String, String> out = new LinkedHashMap<>();
        List<String> lines;
        try {
            lines = Files.readAllLines(file().toPath(), StandardCharsets.UTF_8);
        } catch (IOException e) {
            throw new IllegalStateException("cannot read " + file().getAbsolutePath(), e);
        }
        for (String line : lines) {
            String text = line.trim();
            if (text.isEmpty() || text.startsWith("#")) continue;
            int hash = text.indexOf(" #");
            String id = (hash < 0 ? text : text.substring(0, hash)).trim();
            String reason = hash < 0 ? "" : text.substring(hash + 2).trim();
            if (id.startsWith(fixture + ":")) out.put(id, reason);
        }
        return out;
    }

    /**
     * Fails unless the cases of {@code fixture} that failed are exactly those listed: {@code cases} are the ids of
     * all its cases that ran, {@code failures} the failing ones with what went wrong. At least {@code minimum} cases
     * must have run.
     */
    public static void check(String fixture, Collection<String> cases, Map<String, String> failures, int minimum) {
        Set<String> all = new TreeSet<>(cases);
        if (all.size() < minimum) fail(fixture + ": only " + all.size() + " cases ran, expected at least " + minimum);
        Map<String, String> listed = listed(fixture);
        List<String> problems = new ArrayList<>();
        for (Map.Entry<String, String> f : failures.entrySet()) {
            if (!listed.containsKey(f.getKey())) problems.add("FAILS, NOT LISTED: " + f.getKey() + "\n    " + f.getValue());
        }
        for (String id : listed.keySet()) {
            if (!all.contains(id)) problems.add("LISTED, NO SUCH CASE: " + id);
            else if (!failures.containsKey(id)) problems.add("LISTED, NOW PASSES (remove it from the list): " + id);
        }
        if (!problems.isEmpty()) {
            StringBuilder b = new StringBuilder(fixture + ": " + failures.size() + " of " + all.size()
                    + " cases fail; " + listed.size() + " are listed in " + file().getName() + ".\n");
            for (String p : problems) b.append("  ").append(p).append('\n');
            fail(b.toString());
        }
    }

    /** The first 12 hexadecimal digits of the SHA-256 of {@code text}: a case id for a fixture without names. */
    public static String hash(String text) {
        try {
            byte[] d = MessageDigest.getInstance("SHA-256").digest(text.getBytes(StandardCharsets.UTF_8));
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < 6; i++) b.append(String.format("%02x", d[i] & 0xff));
            return b.toString();
        } catch (NoSuchAlgorithmException e) {
            throw new IllegalStateException(e);
        }
    }
}

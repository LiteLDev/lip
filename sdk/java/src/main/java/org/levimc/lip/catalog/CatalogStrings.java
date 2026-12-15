package org.levimc.lip.catalog;

import org.levimc.lip.engine.Cancel;

import java.util.Locale;

/** Pure-Java string, identifier, cancellation, and error-formatting helpers for the catalogue SDK. */
public final class CatalogStrings {
    public static final String LEVILAMINA_PACKAGE_ID = "github.com/LiteLDev/LeviLamina";

    private CatalogStrings() {
    }

    /** {@code s} trimmed; "" for null. */
    public static String trim(String s) {
        return s == null ? "" : s.trim();
    }

    /** ASCII-lowercase key of an id or identity. */
    public static String key(String id) {
        return id == null ? "" : id.trim().toLowerCase(Locale.ROOT);
    }

    /** {@code s} with A-Z replaced by a-z, and nothing else changed; "" for null. */
    public static String asciiLower(String s) {
        if (s == null) return "";
        char[] c = s.toCharArray();
        for (int i = 0; i < c.length; i++) if (c[i] >= 'A' && c[i] <= 'Z') c[i] = (char) (c[i] + ('a' - 'A'));
        return new String(c);
    }

    /** Whether two strings are equal ASCII case-insensitively (only A-Z and a-z are folded); false for a null. */
    public static boolean asciiEqualsIgnoreCase(String a, String b) {
        return a != null && b != null && a.length() == b.length() && asciiLower(a).equals(asciiLower(b));
    }

    /** Whether an id or identifier ("owner/repo", "#variant" allowed) names LeviLamina. */
    public static boolean isLeviLamina(String packageId) {
        return Catalog.Index.lookupKey(packageId).equals("github.com/liteldev/levilamina");
    }

    /** Fails with {@link CatalogException#ERR_PKG_TASK_CANCELLED} once {@code c} (or null: never) is cancelled. */
    public static void check(Cancel c) throws CatalogException {
        if (c != null && c.isCancelled()) {
            throw CatalogException.cancelled();
        }
    }

    /** A token cancelled with {@code parent} (null: none) or after {@code millis}. */
    public static Cancel child(Cancel parent, long millis) {
        Cancel c = new Cancel().withTimeout(millis);
        if (parent != null) {
            parent.onCancel(c::cancel);
        }
        return c;
    }

    /**
     * The detail of a failure for logs and UI: its message, then each cause that adds one, with internal content
     * package prefixes stripped via {@link LegacyVariants#displayText}.
     */
    public static String message(Throwable t) {
        if (t == null) return "";
        StringBuilder b = new StringBuilder(t.getMessage() != null ? t.getMessage() : t.toString());
        for (Throwable c = t.getCause(); c != null && c != c.getCause(); c = c.getCause()) {
            String m = c.getMessage();
            if (m != null && !m.isEmpty() && b.indexOf(m) < 0) b.append("\n  caused by: ").append(m);
        }
        return LegacyVariants.displayText(b.toString());
    }
}

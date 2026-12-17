package org.levimc.lip.internal;

import java.util.Locale;
import java.util.regex.Pattern;

/** Internal helpers for legacy client variants and internal package display formatting. */
public final class LegacyVariantsCore {
    public static final String INTERNAL_PREFIX = SourceChecks.INTERNAL_PREFIX;
    public static final String CLIENT = "client";
    private static final Pattern INTERNAL = Pattern.compile(Pattern.quote(INTERNAL_PREFIX), Pattern.CASE_INSENSITIVE);

    private LegacyVariantsCore() {
    }

    public static String base(String name) {
        if (name == null) return null;
        if (name.equals(CLIENT)) return "";
        if (name.startsWith(CLIENT + "_") && name.length() > CLIENT.length() + 1) {
            return name.substring(CLIENT.length() + 1);
        }
        return null;
    }

    public static String foldName(String name) {
        String b = base(name);
        return b != null ? b : name == null ? "" : name;
    }

    public static boolean same(String a, String b) {
        return foldName(a == null ? "" : a.trim()).equalsIgnoreCase(foldName(b == null ? "" : b.trim()));
    }

    public static String legacy(String variant) {
        return variant == null || variant.isEmpty() ? CLIENT : CLIENT + "_" + variant;
    }

    private static boolean isInternal(String id) {
        return id != null && id.trim().toLowerCase(Locale.ROOT).startsWith(INTERNAL_PREFIX);
    }

    public static String displayIdentity(String identity) {
        if (identity == null) return "";
        if (isInternal(identity)) identity = identity.trim().substring(INTERNAL_PREFIX.length());
        int hash = identity.indexOf('#');
        if (hash < 0) return identity;
        String b = base(identity.substring(hash + 1));
        if (b == null) return identity;
        return b.isEmpty() ? identity.substring(0, hash) : identity.substring(0, hash + 1) + b;
    }

    public static String displayId(String id) {
        if (id == null) return "";
        return isInternal(id) ? id.trim().substring(INTERNAL_PREFIX.length()) : id;
    }

    public static String displayText(String message) {
        return message == null ? null : INTERNAL.matcher(message).replaceAll("");
    }
}

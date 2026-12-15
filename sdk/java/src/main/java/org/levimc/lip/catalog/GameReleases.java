package org.levimc.lip.catalog;

/** Helpers over {@link GameRelease}: its channel and its order. */
public final class GameReleases {
    public static final String CHANNEL_RELEASE = "Release";
    public static final String CHANNEL_BETA = "Beta";

    private GameReleases() {
    }

    /**
     * The channel a version name says: Bedrock numbers its builds major.minor.patch.build and gives preview (beta)
     * builds a build number of 20 or more, such as 1.21.60.21; release builds stay below it, such as 1.21.51.02.
     */
    public static String channelOf(String versionName) {
        if (versionName == null) return CHANNEL_RELEASE;
        String[] parts = versionName.trim().split("\\.");
        if (parts.length >= 4) {
            try {
                if (Integer.parseInt(parts[3]) >= 20) return CHANNEL_BETA;
            } catch (NumberFormatException ignored) {
                // not a number: a release
            }
        }
        return CHANNEL_RELEASE;
    }

    /** Whether a build is a release: neither listed as a beta nor named as one ({@link #channelOf}). */
    public static boolean isRelease(GameRelease r) {
        return r != null && r.versionName() != null && !r.isBeta() && !CHANNEL_BETA.equals(channelOf(r.versionName()));
    }

    /** Orders by version name numerically, the newest first, then by the build number, the largest first. */
    public static int compareNewestFirst(GameRelease a, GameRelease b) {
        int byName = compareVersionNames(b.versionName(), a.versionName());
        return byName != 0 ? byName : Long.compare(b.versionCode(), a.versionCode());
    }

    static int compareVersionNames(String a, String b) {
        if (a == null || b == null) return a == null ? (b == null ? 0 : -1) : 1;
        String[] pa = a.split("\\.");
        String[] pb = b.split("\\.");
        int len = Math.max(pa.length, pb.length);
        for (int i = 0; i < len; i++) {
            long va = i < pa.length ? parse(pa[i]) : 0;
            long vb = i < pb.length ? parse(pb[i]) : 0;
            if (va != vb) return Long.compare(va, vb);
        }
        return 0;
    }

    private static long parse(String part) {
        try {
            return Long.parseLong(part.replaceAll("[^0-9]", ""));
        } catch (NumberFormatException e) {
            return 0;
        }
    }
}

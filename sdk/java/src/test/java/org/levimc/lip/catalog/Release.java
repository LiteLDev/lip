package org.levimc.lip.catalog;

/** A build of the game for tests, as a launcher lists it. */
public final class Release implements GameRelease {
    public final long versionCode;
    final String versionName;
    final boolean beta;

    public Release(long versionCode, String versionName, long size, long seenAt) {
        this(versionCode, versionName, false);
    }

    public Release(long versionCode, String versionName, boolean beta) {
        this.versionCode = versionCode;
        this.versionName = versionName;
        this.beta = beta;
    }

    @Override
    public String versionName() {
        return versionName;
    }

    @Override
    public long versionCode() {
        return versionCode;
    }

    @Override
    public boolean isBeta() {
        return beta;
    }

    @Override
    public String toString() {
        return versionName + " (" + versionCode + ")";
    }
}

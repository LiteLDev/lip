package org.levimc.lip.versions;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/** A parsed SemVer 2.0.0 version without a leading {@code v} (protocol/lip-sdk.3.scd, "versions"). */
public final class SemVer {
    private final long major;
    private final long minor;
    private final long patch;
    private final List<String> prerelease;
    private final List<String> build;

    public SemVer(long major, long minor, long patch, List<String> prerelease, List<String> build) {
        this.major = major;
        this.minor = minor;
        this.patch = patch;
        this.prerelease = prerelease == null ? Collections.emptyList()
                : Collections.unmodifiableList(new ArrayList<>(prerelease));
        this.build = build == null ? Collections.emptyList()
                : Collections.unmodifiableList(new ArrayList<>(build));
    }

    public long major() {
        return major;
    }

    public long minor() {
        return minor;
    }

    public long patch() {
        return patch;
    }

    public List<String> prerelease() {
        return prerelease;
    }

    public List<String> build() {
        return build;
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof SemVer)) return false;
        SemVer other = (SemVer) o;
        return major == other.major && minor == other.minor && patch == other.patch
                && prerelease.equals(other.prerelease) && build.equals(other.build);
    }

    @Override
    public int hashCode() {
        return Objects.hash(major, minor, patch, prerelease, build);
    }

    @Override
    public String toString() {
        StringBuilder b = new StringBuilder();
        b.append(major).append('.').append(minor).append('.').append(patch);
        if (!prerelease.isEmpty()) b.append('-').append(String.join(".", prerelease));
        if (!build.isEmpty()) b.append('+').append(String.join(".", build));
        return b.toString();
    }
}

package org.levimc.lip.ids;

import java.util.Objects;

/**
 * A classified key of {@code deps} (protocol/lip-sdk.3.scd, "Dependency kinds"): {@link #kind()} is "fake", "ignored",
 * "virtual" or "normal"; field {@code short} is spelled {@link #isShort()} in Java.
 */
public final class DependencyKey {
    private final String key;
    private final String kind;
    private final boolean isShort;
    private final String expanded;
    private final String id;
    private final String variant;
    private final String buildHint;
    private final String canonical;

    public DependencyKey(String key, String kind, boolean isShort, String expanded,
            String id, String variant, String buildHint, String canonical) {
        this.key = key;
        this.kind = kind;
        this.isShort = isShort;
        this.expanded = expanded;
        this.id = id;
        this.variant = variant;
        this.buildHint = buildHint;
        this.canonical = canonical;
    }

    public String key() {
        return key;
    }

    public String kind() {
        return kind;
    }

    public boolean isShort() {
        return isShort;
    }

    public String expanded() {
        return expanded;
    }

    public String id() {
        return id;
    }

    public String variant() {
        return variant;
    }

    public String buildHint() {
        return buildHint;
    }

    public String canonical() {
        return canonical;
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof DependencyKey)) return false;
        DependencyKey other = (DependencyKey) o;
        return isShort == other.isShort
                && Objects.equals(key, other.key)
                && Objects.equals(kind, other.kind)
                && Objects.equals(expanded, other.expanded)
                && Objects.equals(id, other.id)
                && Objects.equals(variant, other.variant)
                && Objects.equals(buildHint, other.buildHint)
                && Objects.equals(canonical, other.canonical);
    }

    @Override
    public int hashCode() {
        return Objects.hash(key, kind, isShort, expanded, id, variant, buildHint, canonical);
    }

    @Override
    public String toString() {
        return kind + " " + key;
    }
}

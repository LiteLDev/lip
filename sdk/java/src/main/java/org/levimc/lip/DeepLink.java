package org.levimc.lip;

import java.util.Objects;

import org.levimc.lip.internal.Ids;

/** A parsed {@code levimc:} link (protocol/lip-uri.7.scd; protocol/lip-sdk.3.scd, "Lip"). */
public final class DeepLink {
    private final String action;
    private final String modulePath;
    private final String version;
    private final String variant;
    private final String side;

    public DeepLink(String action, String modulePath, String version, String variant, String side) {
        this.action = action == null ? "" : action;
        this.modulePath = modulePath == null ? "" : modulePath;
        this.version = version == null ? "" : version;
        this.variant = variant == null ? "" : variant;
        this.side = side == null ? "" : side;
    }

    public String action() {
        return action;
    }

    public String modulePath() {
        return modulePath;
    }

    public String version() {
        return version;
    }

    public String variant() {
        return variant;
    }

    public String side() {
        return side;
    }

    public String packageArgument() {
        return modulePath + (variant.isEmpty() ? "" : "#" + variant) + (version.isEmpty() ? "" : "@" + version);
    }

    /** Fails with ERR_PKG_INVALID_ARGUMENT if the canonical link is invalid or changes the fields. */
    public String format() throws LipException {
        return Ids.formatLink(this);
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof DeepLink)) return false;
        DeepLink d = (DeepLink) o;
        return action.equals(d.action) && modulePath.equals(d.modulePath) && version.equals(d.version)
                && variant.equals(d.variant) && side.equals(d.side);
    }

    @Override
    public int hashCode() {
        return Objects.hash(action, modulePath, version, variant, side);
    }

    @Override
    public String toString() {
        return "DeepLink{" + packageArgument() + (side.isEmpty() ? "" : ", side=" + side) + "}";
    }
}

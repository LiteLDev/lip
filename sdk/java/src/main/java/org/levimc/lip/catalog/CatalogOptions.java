package org.levimc.lip.catalog;

import java.net.URI;
import java.util.Objects;

/** Options for opening a {@link CatalogClient} (prot/lip-sdk.3.scd, "catalog"). */
public final class CatalogOptions {
    private final URI baseUrl;
    private final String side;
    private final String platform;
    private final int maxAge;

    public CatalogOptions(URI baseUrl, String side, String platform, int maxAge) {
        this.baseUrl = baseUrl;
        this.side = side == null ? "" : side;
        this.platform = platform == null ? "" : platform;
        this.maxAge = maxAge;
    }

    public URI baseUrl() {
        return baseUrl;
    }

    public String side() {
        return side;
    }

    public String platform() {
        return platform;
    }

    public int maxAge() {
        return maxAge;
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof CatalogOptions)) return false;
        CatalogOptions other = (CatalogOptions) o;
        return maxAge == other.maxAge && Objects.equals(baseUrl, other.baseUrl)
                && side.equals(other.side) && platform.equals(other.platform);
    }

    @Override
    public int hashCode() {
        return Objects.hash(baseUrl, side, platform, maxAge);
    }
}

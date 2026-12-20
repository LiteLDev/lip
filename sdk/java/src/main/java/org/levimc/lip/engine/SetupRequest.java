package org.levimc.lip.engine;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/**
 * Request for {@link Engine#planSetup} and {@link Engine#setup} (protocol/lip-setup.1.scd; protocol/lip-sdk.3.scd,
 * "Workspace setup"): {@link #build()} is "", "windows" or "linux".
 */
public final class SetupRequest {
    private final String game;
    private final String build;
    private final boolean loader;
    private final String loaderVersion;
    private final List<String> extraRequests;

    public SetupRequest(String game, String build, boolean loader, String loaderVersion, List<String> extraRequests) {
        this.game = game;
        this.build = build == null ? "" : build;
        this.loader = loader;
        this.loaderVersion = loaderVersion;
        this.extraRequests = extraRequests == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(extraRequests));
    }

    public String game() { return game; }
    public String build() { return build; }
    public boolean loader() { return loader; }
    public String loaderVersion() { return loaderVersion; }
    public List<String> extraRequests() { return extraRequests; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof SetupRequest)) return false;
        SetupRequest r = (SetupRequest) o;
        return loader == r.loader && Objects.equals(game, r.game) && build.equals(r.build)
                && Objects.equals(loaderVersion, r.loaderVersion) && extraRequests.equals(r.extraRequests);
    }

    @Override
    public int hashCode() {
        return Objects.hash(game, build, loader, loaderVersion, extraRequests);
    }
}

package org.levimc.lip.host;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/** Result returned by {@link AssetHandler#planInstall} (protocol/lip-sdk.3.scd, "Host interfaces"). */
public final class AssetPlanResult {
    private final List<PlannedWrite> writes;
    private final String state;

    public AssetPlanResult(List<PlannedWrite> writes, String state) {
        this.writes = writes == null ? Collections.<PlannedWrite>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(writes));
        this.state = state;
    }

    public List<PlannedWrite> writes() { return writes; }

    public String state() { return state; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof AssetPlanResult)) return false;
        AssetPlanResult other = (AssetPlanResult) o;
        return writes.equals(other.writes) && Objects.equals(state, other.state);
    }

    @Override
    public int hashCode() {
        return Objects.hash(writes, state);
    }
}

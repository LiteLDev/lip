package org.levimc.lip.engine;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/** Installed packages split into explicit and implicit {@code <identity>@<version>} lists (protocol/lip-list.1.scd). */
public final class InstalledList {
    private final List<String> explicit;
    private final List<String> implicit;

    public InstalledList(List<String> explicit, List<String> implicit) {
        this.explicit = explicit == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(explicit));
        this.implicit = implicit == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(implicit));
    }

    public List<String> explicit() { return explicit; }
    public List<String> implicit() { return implicit; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof InstalledList)) return false;
        InstalledList other = (InstalledList) o;
        return explicit.equals(other.explicit) && implicit.equals(other.implicit);
    }

    @Override
    public int hashCode() {
        return Objects.hash(explicit, implicit);
    }
}

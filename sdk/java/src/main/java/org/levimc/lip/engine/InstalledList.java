package org.levimc.lip.engine;

import java.util.Collections;
import java.util.List;

/** The identities of the installed packages (cli "list"), in installation order. */
public final class InstalledList {
    private final List<String> explicit;

    /** Those explicitly installed. */
    public List<String> explicit() {
        return explicit;
    }

    private final List<String> implicit;

    /** Those installed as dependencies only. */
    public List<String> implicit() {
        return implicit;
    }

    InstalledList(List<String> explicit, List<String> implicit) {
        this.explicit = Collections.unmodifiableList(explicit);
        this.implicit = Collections.unmodifiableList(implicit);
    }
}

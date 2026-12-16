package org.levimc.lip.engine;

import java.util.Collections;
import java.util.List;

/** The identities of the installed packages (cli "list"), in installation order. */
public final class InstalledList {
    /** Those explicitly installed. */
    public final List<String> explicit;

    /** Those installed as dependencies only. */
    public final List<String> implicit;

    InstalledList(List<String> explicit, List<String> implicit) {
        this.explicit = Collections.unmodifiableList(explicit);
        this.implicit = Collections.unmodifiableList(implicit);
    }
}

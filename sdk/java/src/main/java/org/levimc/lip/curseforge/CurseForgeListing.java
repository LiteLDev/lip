package org.levimc.lip.curseforge;

import java.util.Collections;
import java.util.List;

/**
 * What was read of a {@link CurseForgeFeed}: the projects it lists, in the order CurseForge gave them, and whether
 * every project of the order was read. Immutable.
 */
public final class CurseForgeListing {
    /** Nothing read yet. */
    public static final CurseForgeListing EMPTY = new CurseForgeListing(Collections.<CurseForgeProject>emptyList(), false);

    final List<CurseForgeProject> projects;
    public List<CurseForgeProject> projects() {
        return projects;
    }
    final boolean exhausted;
    public boolean exhausted() {
        return exhausted;
    }

    CurseForgeListing(List<CurseForgeProject> projects, boolean exhausted) {
        this.projects = projects;
        this.exhausted = exhausted;
    }
}

package org.levimc.lip.curseforge;

import java.util.List;

/**
 * A project of CurseForge as its page shows it ({@link CurseForgeCatalog#detail}): the versions of its packages
 * (lip-package(7), "CurseForge"), the highest first, and its description as text. Immutable.
 */
public final class CurseForgeDetail {
    final String id;
    /** The package id, {@code curseforge.com/<project>}. */
    public String id() {
        return id;
    }
    final List<String> versions;
    /** The versions of its packages, one for each installable file, from the highest to the lowest. */
    public List<String> versions() {
        return versions;
    }
    final String latest;
    /** The newest version that is not a prerelease, else the newest; null when it has none. */
    public String latest() {
        return latest;
    }
    final String readme;
    /** Its description as plain text; null when it has none that can be read. */
    public String readme() {
        return readme;
    }

    CurseForgeDetail(String id, List<String> versions, String latest, String readme) {
        this.id = id;
        this.versions = versions;
        this.latest = latest;
        this.readme = readme;
    }
}

package org.levimc.lip.curseforge;

import java.util.List;

/**
 * A project of CurseForge as its page shows it ({@link CurseForgeCatalog#detail}): the versions of its packages
 * (lip-package(7), "CurseForge"), the highest first, and its description as text. Immutable.
 */
public final class CurseForgeDetail {
    /** The package id, {@code curseforge.com/<project>}. */
    public final String id;
    /** The versions of its packages, one for each installable file, from the highest to the lowest. */
    public final List<String> versions;
    /** The newest version that is not a prerelease, else the newest; null when it has none. */
    public final String latest;
    /** Its description as plain text; null when it has none that can be read. */
    public final String readme;

    CurseForgeDetail(String id, List<String> versions, String latest, String readme) {
        this.id = id;
        this.versions = versions;
        this.latest = latest;
        this.readme = readme;
    }
}

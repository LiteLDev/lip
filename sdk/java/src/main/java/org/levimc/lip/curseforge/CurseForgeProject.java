package org.levimc.lip.curseforge;

import java.util.List;

/**
 * A project of CurseForge as a browsing list shows it ({@link CurseForgeFeed}), installable as the package
 * {@link #id} (lip-package(7), "CurseForge"). Immutable.
 */
public final class CurseForgeProject {
    /** The package id, {@code curseforge.com/<project>}. */
    public final String id;
    public final String name;
    /** Its summary; "" when none. */
    public final String summary;
    /** The name of its first author; "" when none. */
    public final String owner;
    /** The slugs of its categories, each once. */
    public final List<String> tags;
    /**
     * The versions of the game, a.b.c, of its latest installable files ({@link CurseForgeCatalog#gameVersion}), the
     * highest first.
     */
    public final List<String> gameVersions;
    /** How many times it was downloaded; null when CurseForge does not say. */
    public final Long downloads;
    /** When it was last modified, and when it was created, as CurseForge writes them; "" when unknown. */
    public final String updated, created;
    /** Its page, an https:// URL; "" when none. */
    public final String url;

    CurseForgeProject(String id, String name, String summary, String owner, List<String> tags, List<String> gameVersions,
                      Long downloads, String updated, String created, String url) {
        this.id = id;
        this.name = name;
        this.summary = summary;
        this.owner = owner;
        this.tags = tags;
        this.gameVersions = gameVersions;
        this.downloads = downloads;
        this.updated = updated;
        this.created = created;
        this.url = url;
    }

    @Override
    public String toString() {
        return "CurseForgeProject{" + id + "}";
    }
}

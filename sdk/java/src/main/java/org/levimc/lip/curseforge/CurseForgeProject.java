package org.levimc.lip.curseforge;

import java.util.List;

/**
 * A project of CurseForge as a browsing list shows it ({@link CurseForgeFeed}), installable as the package
 * {@link #id} (lip-package(7), "CurseForge"). Immutable.
 */
public final class CurseForgeProject {
    final String id;
    /** The package id, {@code curseforge.com/<project>}. */
    public String id() {
        return id;
    }
    final String name;
    public String name() {
        return name;
    }
    final String summary;
    /** Its summary; "" when none. */
    public String summary() {
        return summary;
    }
    final String owner;
    /** The name of its first author; "" when none. */
    public String owner() {
        return owner;
    }
    final List<String> tags;
    /** The slugs of its categories, each once. */
    public List<String> tags() {
        return tags;
    }
    final List<String> gameVersions;
    /**
     * The versions of the game, a.b.c, of its latest installable files ({@link CurseForgeCatalog#gameVersion}), the
     * highest first.
     */
    public List<String> gameVersions() {
        return gameVersions;
    }
    final Long downloads;
    /** How many times it was downloaded; null when CurseForge does not say. */
    public Long downloads() {
        return downloads;
    }
    final String updated;
    /** When it was last modified, and when it was created, as CurseForge writes them; "" when unknown. */
    public String updated() {
        return updated;
    }
    final String created;
    public String created() {
        return created;
    }
    final String url;
    /** Its page, an https:// URL; "" when none. */
    public String url() {
        return url;
    }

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

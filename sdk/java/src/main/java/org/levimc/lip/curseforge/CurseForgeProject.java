package org.levimc.lip.curseforge;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/** A CurseForge project in a browsing feed (prot/lip-sdk.3.scd, "curseforge"). */
public final class CurseForgeProject {
    private final String id;
    private final String name;
    private final String summary;
    private final String owner;
    private final List<String> tags;
    private final List<String> gameVersions;
    private final Long downloads;
    private final String updated;
    private final String created;
    private final String url;

    public CurseForgeProject(String id, String name, String summary, String owner, List<String> tags,
            List<String> gameVersions, Long downloads, String updated, String created, String url) {
        this.id = id == null ? "" : id;
        this.name = name == null ? "" : name;
        this.summary = summary == null ? "" : summary;
        this.owner = owner == null ? "" : owner;
        this.tags = tags == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(tags));
        this.gameVersions = gameVersions == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(gameVersions));
        this.downloads = downloads;
        this.updated = updated == null ? "" : updated;
        this.created = created == null ? "" : created;
        this.url = url == null ? "" : url;
    }

    public String id() {
        return id;
    }

    public String name() {
        return name;
    }

    public String summary() {
        return summary;
    }

    public String owner() {
        return owner;
    }

    public List<String> tags() {
        return tags;
    }

    public List<String> gameVersions() {
        return gameVersions;
    }

    public Long downloads() {
        return downloads;
    }

    public String updated() {
        return updated;
    }

    public String created() {
        return created;
    }

    public String url() {
        return url;
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof CurseForgeProject)) return false;
        CurseForgeProject p = (CurseForgeProject) o;
        return id.equals(p.id) && name.equals(p.name) && summary.equals(p.summary) && owner.equals(p.owner)
                && tags.equals(p.tags) && gameVersions.equals(p.gameVersions) && Objects.equals(downloads, p.downloads)
                && updated.equals(p.updated) && created.equals(p.created) && url.equals(p.url);
    }

    @Override
    public int hashCode() {
        return Objects.hash(id, name, summary, owner, tags, gameVersions, downloads, updated, created, url);
    }

    @Override
    public String toString() {
        return "CurseForgeProject{" + id + "}";
    }
}

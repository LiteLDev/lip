package org.levimc.lip.curseforge;

import java.time.Instant;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/** Metadata of one file of a CurseForge project for {@link CurseForge#fileGroups}. */
public final class CurseForgeFile {
    private final long id;
    private final String fileName;
    private final int releaseType;
    private final List<String> gameVersions;
    private final Instant fileDate;

    public CurseForgeFile(long id, String fileName, int releaseType, List<String> gameVersions, Instant fileDate) {
        this.id = id;
        this.fileName = fileName == null ? "" : fileName;
        this.releaseType = releaseType;
        this.gameVersions = gameVersions == null ? Collections.<String>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(gameVersions));
        this.fileDate = fileDate;
    }

    public long id() {
        return id;
    }

    public String fileName() {
        return fileName;
    }

    public int releaseType() {
        return releaseType;
    }

    public List<String> gameVersions() {
        return gameVersions;
    }

    public Instant fileDate() {
        return fileDate;
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof CurseForgeFile)) return false;
        CurseForgeFile f = (CurseForgeFile) o;
        return id == f.id && releaseType == f.releaseType && fileName.equals(f.fileName)
                && gameVersions.equals(f.gameVersions) && Objects.equals(fileDate, f.fileDate);
    }

    @Override
    public int hashCode() {
        return Objects.hash(id, fileName, releaseType, gameVersions, fileDate);
    }

    @Override
    public String toString() {
        return "CurseForgeFile{" + id + ", " + fileName + "}";
    }
}

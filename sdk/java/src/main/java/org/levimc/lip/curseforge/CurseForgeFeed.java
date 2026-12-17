package org.levimc.lip.curseforge;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

/** One page of CurseForge browsing results (prot/lip-sdk.3.scd, "curseforge"). */
public final class CurseForgeFeed {
    private final List<CurseForgeProject> items;
    private final long total;

    public CurseForgeFeed(List<CurseForgeProject> items, long total) {
        this.items = items == null ? Collections.<CurseForgeProject>emptyList()
                : Collections.unmodifiableList(new ArrayList<>(items));
        this.total = total;
    }

    public List<CurseForgeProject> items() {
        return items;
    }

    public long total() {
        return total;
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof CurseForgeFeed)) return false;
        CurseForgeFeed f = (CurseForgeFeed) o;
        return total == f.total && items.equals(f.items);
    }

    @Override
    public int hashCode() {
        return Objects.hash(items, total);
    }

    @Override
    public String toString() {
        return "CurseForgeFeed{" + items.size() + "/" + total + "}";
    }
}

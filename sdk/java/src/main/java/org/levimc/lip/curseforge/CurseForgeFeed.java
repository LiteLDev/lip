package org.levimc.lip.curseforge;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.levimc.lip.LipException;
import org.levimc.lip.catalog.Catalog;
import org.levimc.lip.engine.Cancel;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Set;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.ExecutionException;

/**
 * The projects of CurseForge that one search lists, in one order, read a page of the search API at a time
 * (lip-tui(1), "CurseForge"). A project is listed when it is of a class whose content a server uses
 * ({@link CurseForgeCatalog#CLASS_SLUGS}) and one of its latest files is installable. {@link CurseForgeCatalog#feed}
 * gives one. Safe for concurrent use.
 */
public final class CurseForgeFeed {
    /** How many projects a page of the search API has at most. */
    public static final int PAGE_SIZE = 50;
    /** How many projects the search API gives at most, from the first. */
    public static final int LIMIT = 10000;

    private final CurseForgeCatalog catalog;
    private final String search;
    private final String sort;
    private final Object gate = new Object();
    private final List<CurseForgeProject> projects = new ArrayList<>();
    private CompletableFuture<Void> reading;
    private int read;
    private int total = -1;

    CurseForgeFeed(CurseForgeCatalog catalog, String search, String sort) {
        this.catalog = catalog;
        this.search = search;
        this.sort = sort;
    }

    /** What was read. */
    public CurseForgeListing listing() {
        synchronized (gate) {
            boolean exhausted = total >= 0 && read >= Math.min(total, LIMIT);
            return new CurseForgeListing(Collections.unmodifiableList(new ArrayList<>(projects)), exhausted);
        }
    }

    /** Whether a page is being read. */
    public boolean reading() {
        synchronized (gate) {
            return reading != null && !reading.isDone();
        }
    }

    /**
     * Reads the next page, unless every one was; a call while a page is read waits for that one.
     *
     * @throws LipException {@code ERR_PKG_INDEX_UNAVAILABLE} when the page cannot be read (the next call reads it
     *                      again); {@code ERR_PKG_TASK_CANCELLED} when cancel fires
     */
    public void readNext(Cancel cancel) throws LipException {
        while (true) {
            CompletableFuture<Void> f;
            boolean mine = false;
            synchronized (gate) {
                if (reading == null || reading.isDone()) {
                    reading = new CompletableFuture<>();
                    mine = true;
                }
                f = reading;
            }
            if (mine) {
                try {
                    read(cancel);
                    f.complete(null);
                } catch (LipException | RuntimeException e) {
                    f.completeExceptionally(e);
                    throw e;
                }
                return;
            }
            try {
                CurseForgeCatalog.await(f, cancel);
                return;
            } catch (LipException e) {
                // The read this caller waited on was cancelled by the caller that started it: read again.
                boolean retry = LipException.ERR_PKG_TASK_CANCELLED.equals(e.code()) && f.isDone()
                        && (cancel == null || !cancel.isCancelled());
                if (!retry) throw e;
            }
        }
    }

    private void read(Cancel cancel) throws LipException {
        int index;
        synchronized (gate) {
            if (total >= 0 && read >= Math.min(total, LIMIT)) return;
            index = read;
        }
        Set<Integer> classes = catalog.classes(cancel);
        JsonElement doc = catalog.readJson(cancel, pageUrl(index));
        JsonElement data = doc.isJsonObject() ? doc.getAsJsonObject().get("data") : null;
        if (data == null || !data.isJsonArray()) {
            throw CurseForgeCatalog.unavailable("CurseForge answered a search in a form the SDK does not read", null);
        }
        JsonArray page = data.getAsJsonArray();
        int count = page.size();
        int t = index + count;
        JsonElement pagination = doc.getAsJsonObject().get("pagination");
        if (count >= PAGE_SIZE && pagination != null && pagination.isJsonObject()) {
            long n = CurseForgeCatalog.integer(pagination.getAsJsonObject().get("totalCount"));
            if (n >= 0) t = (int) Math.min(n, Integer.MAX_VALUE);
        }
        // A short page is the last one, whatever the total says.
        List<CurseForgeProject> found = new ArrayList<>();
        for (JsonElement p : page) {
            CurseForgeProject project = p.isJsonObject() ? CurseForgeCatalog.project((JsonObject) p, classes) : null;
            if (project != null) found.add(project);
        }
        synchronized (gate) {
            projects.addAll(found);
            read = index + count;
            total = t;
        }
    }

    /** The URL of the page of the search that starts at index. */
    String pageUrl(int index) {
        int field = Catalog.Search.SORT_UPDATED.equals(sort) ? 3 : Catalog.Search.SORT_NEWEST.equals(sort) ? 11 : 2;
        String url = CurseForgeCatalog.API + "/mods/search?gameId=" + CurseForgeCatalog.GAME_ID + "&sortField=" + field
                + "&sortOrder=desc&index=" + index + "&pageSize=" + PAGE_SIZE;
        return search.isEmpty() ? url : url + "&searchFilter=" + CurseForgeCatalog.percentEncode(search);
    }

    static void unwrap(ExecutionException e) throws LipException {
        Throwable c = e.getCause();
        if (c instanceof LipException) throw (LipException) c;
        if (c instanceof RuntimeException) throw (RuntimeException) c;
        throw CurseForgeCatalog.unavailable(String.valueOf(c), c);
    }
}

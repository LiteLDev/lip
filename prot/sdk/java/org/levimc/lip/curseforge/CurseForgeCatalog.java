// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.curseforge;

import java.util.List;

import okhttp3.OkHttpClient;

import org.levimc.lip.LipException;
import org.levimc.lip.engine.Cancel;

/**
 * Browses CurseForge (prot/lip-tui.1.scd, "CurseForge") with an API key that the host gives, and keeps nothing on
 * disk: the projects of a search in an order ({@link #feed}), and the page of a project ({@link #detail}). It sends
 * HTTPS GETs with the header {@code x-api-key} to {@link #API}, following redirects, and none without a key
 * ({@link #available()}). A feed of a search in an order is kept for ten minutes ({@link #MAX_AGE_MS}), and so are the
 * classes of Minecraft Bedrock and the pages of the projects. Safe for concurrent use.
 */
public final class CurseForgeCatalog {
    static {
        if (true) throw new UnsupportedOperationException();
    }

    /** The CurseForge API. */
    public static final String API = "https://api.curseforge.com/v1";

    /** The id of Minecraft Bedrock on CurseForge. */
    public static final int GAME_ID = 78022;

    /** The slugs of the classes of Minecraft Bedrock whose content a server uses: addons, maps, worlds, texture-packs, scripts. */
    public static final List<String> CLASS_SLUGS;

    /** How long a feed, the classes and the page of a project are kept: ten minutes. */
    public static final long MAX_AGE_MS;

    /** A client that sends its requests with http and the API key apiKey (null or "": none, and no request). */
    public CurseForgeCatalog(OkHttpClient http, String apiKey) { throw new UnsupportedOperationException(); }

    /** Whether CurseForge can be read: not without an API key. */
    public boolean available() { throw new UnsupportedOperationException(); }

    /** Whether a package id (a variant after '#' ignored) is that of a project of CurseForge. */
    public static boolean isProject(String id) { throw new UnsupportedOperationException(); }

    /**
     * The feed of a search (trimmed) in an order, one of {@code Catalog.Search.SORTS}: relevance and popularity read
     * the same one, by popularity (sortField 2); updated, the last modified first (3); newest, the last created first
     * (11).
     */
    public CurseForgeFeed feed(String search, String sort) { throw new UnsupportedOperationException(); }

    /**
     * The page of a project: the versions of its packages, one for each installable file (prot/lip-package.7.scd,
     * "CurseForge"), and its description as text.
     *
     * @throws LipException {@code ERR_PKG_NOT_FOUND} when id is not that of a project of Minecraft Bedrock;
     *                      {@code ERR_PKG_INDEX_UNAVAILABLE} when CurseForge cannot be read;
     *                      {@code ERR_PKG_TASK_CANCELLED} when cancel fires
     */
    public CurseForgeDetail detail(String id, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /**
     * A game version of CurseForge as the catalogue names it: 1.B.C for 1.B.C, 1.B.0 for 1.B, and 1.A.B for A.B and
     * A.B.C when A is not 1 (prot/lip-package.7.scd, "CurseForge"); null for what is not one.
     */
    public static String gameVersion(String version) { throw new UnsupportedOperationException(); }

    /**
     * The text of HTML: its tags removed, a line break for each break and end of a block, its entities decoded, each
     * line trimmed, and no more than one empty line in a row.
     */
    public static String plainText(String html) { throw new UnsupportedOperationException(); }
}

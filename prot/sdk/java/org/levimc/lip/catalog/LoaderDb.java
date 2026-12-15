// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.catalog;

import java.util.List;
import java.util.Map;

/**
 * The loader list (prot/lip-catalog.7.scd, "Compatibility of the client"): the versions of LeviLamina for each game of an
 * instance, read from the {@code client} of the {@code builds} of the versions of the file of LeviLamina
 * ({@link #fromDetail}; {@link LoaderDbClient} reads it).
 */
public final class LoaderDb {
    private LoaderDb() { throw new UnsupportedOperationException(); }

    public static final String ACTION_INSTALL = "install";

    public static final String ACTION_UPGRADE = "upgrade";

    public static final String ACTION_DOWNGRADE = "downgrade";

    public static final String ACTION_REINSTALL = "reinstall";

    public static final String ACTION_CHANGE = "change";

    public static LoaderDb empty() { throw new UnsupportedOperationException(); }

    /**
     * The loader list of the file of LeviLamina {@code d}: for each version V of it, in its order, each string of the
     * {@code client} of its {@code builds} that is a game of an instance is a game for which the list has the
     * {@code version} of V, once. Strings that are not games are left out; so is a version without a {@code version}.
     */
    public static LoaderDb fromDetail(CatalogModels.Detail d) { throw new UnsupportedOperationException(); }

    public Map<String, List<String>> asMap() { throw new UnsupportedOperationException(); }

    public boolean isEmpty() { throw new UnsupportedOperationException(); }

    public int size() { throw new UnsupportedOperationException(); }

    /**
     * The versions of LeviLamina of the game of an instance gameVersion: those of the games equal to it, each once, in
     * the order of the file; none when it is not a game.
     */
    public List<String> versions(String gameVersion) { throw new UnsupportedOperationException(); }

    public boolean supports(String gameVersion) { throw new UnsupportedOperationException(); }

    public List<String> gameVersions() { throw new UnsupportedOperationException(); }

    public String resolveGame(String spec) { throw new UnsupportedOperationException(); }

    public static boolean versionEqual(String a, String b) { throw new UnsupportedOperationException(); }

    public static boolean hasVersionPrefix(String version, String prefix) { throw new UnsupportedOperationException(); }

    public static String loaderLatest(List<String> list) { throw new UnsupportedOperationException(); }

    public static String loaderLatestStable(List<String> list) { throw new UnsupportedOperationException(); }

    public static String findLoaderVersion(List<String> list, String want) { throw new UnsupportedOperationException(); }

    public static int compareLoaderVersions(String a, String b) { throw new UnsupportedOperationException(); }

    public static String loaderAction(String current, String target) { throw new UnsupportedOperationException(); }

    /** The versions of the game version mcVersion in db: its exact key, else the key equal segment by segment; null when none. */
    public static List<String> resolveSupportedVersions(Map<String, List<String>> db, String mcVersion) { throw new UnsupportedOperationException(); }

    /** The newest version (pre-releases included); "" for none. */
    public static String pickPreferredVersion(List<String> versions) { throw new UnsupportedOperationException(); }

    /** Trimmed, de-duplicated, newest first (stable). */
    public static List<String> sortVersions(List<String> versions) { throw new UnsupportedOperationException(); }

    /** requested in supported (case-insensitive); null when absent. */
    public static String findRequestedVersion(String requested, List<String> supported) { throw new UnsupportedOperationException(); }
}

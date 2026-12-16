// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.catalog;

import java.util.List;

import org.levimc.lip.engine.Cancel;

/**
 * The versions of the client of a platform (prot/lip-catalog.7.scd, "Versions of the client"): the versions of the client of
 * Minecraft that a launcher can set up on it, read from a file below a base URL, {@link #DEFAULT_BASE_URL} unless
 * another is given ({@code gdk/versions/index.json}, {@link #GDK_URL} on levimc.org, for {@code win-x64}, and
 * {@code android/versions/index.json}, {@link #ANDROID_URL}, for {@code android-arm64}, {@code android-arm},
 * {@code android-x64} and {@code android-x86}), through the HTTP cache of {@link CatalogEnv#http()} as the files of
 * the catalogue are kept.
 * Each is a {@link GameRelease}, for {@link InstallPlanner#setupTarget}. {@link Catalog#clientVersions()} gives the
 * one of a catalogue.
 */
public final class ClientVersions {
    /** A version of the client: as the file writes it, and whether it is a preview. */
    public static final class Version implements GameRelease {
        private Version() { throw new UnsupportedOperationException(); }

        public String version() { throw new UnsupportedOperationException(); }

        public boolean preview() { throw new UnsupportedOperationException(); }

        /** The member {@code code} of the file for Android, when it is an integer; 0 otherwise. */
        public long code() { throw new UnsupportedOperationException(); }

        public String versionName() { throw new UnsupportedOperationException(); }

        public long versionCode() { throw new UnsupportedOperationException(); }

        public boolean isBeta() { throw new UnsupportedOperationException(); }
    }

    /** The directory of levimc.org's files of the versions of the client. */
    public static final String DEFAULT_BASE_URL = "https://levimc.org/api/v5/mc/";

    /** The versions of the client for {@code win-x64} on levimc.org. */
    public static final String GDK_URL = "https://levimc.org/api/v5/mc/gdk/versions/index.json";

    /** The versions of the client for Android on levimc.org. */
    public static final String ANDROID_URL = "https://levimc.org/api/v5/mc/android/versions/index.json";

    /** The versions of the client read from levimc.org ({@link #DEFAULT_BASE_URL}). */
    public ClientVersions(CatalogEnv env) { throw new UnsupportedOperationException(); }

    /** The versions of the client read from the files below baseUrl; null or blank means {@link #DEFAULT_BASE_URL}. */
    public ClientVersions(CatalogEnv env, String baseUrl) { throw new UnsupportedOperationException(); }

    /** The versions of the client of the platform of the instances ({@link CatalogEnv#platform()}). */
    public List<Version> load(boolean refresh, Cancel c) throws CatalogException { throw new UnsupportedOperationException(); }

    /**
     * The versions of the client of platform, read through the HTTP cache; none for a platform without a file
     * ({@code urlOf}), without a request.
     *
     * @throws CatalogException {@code ERR_PKG_INDEX_UNAVAILABLE} when neither the site nor the cache has the file,
     *                          which then has no versions; {@code ERR_PKG_TASK_CANCELLED} when c fires
     */
    public List<Version> load(String platform, boolean refresh, Cancel c) throws CatalogException { throw new UnsupportedOperationException(); }

    /** The versions that are not previews, which a launcher can set up for a modpack (prot/lip-catalog.7.scd, "Setting up an instance"). */
    public static List<Version> releases(List<Version> versions) { throw new UnsupportedOperationException(); }
}

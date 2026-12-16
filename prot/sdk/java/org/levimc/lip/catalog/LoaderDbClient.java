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
 * Reads the loader list ({@link LoaderDb}) from the file of LeviLamina of the catalogue
 * ({@code https://levimc.org/api/v5/mods/github.com/LiteLDev/LeviLamina/index.json}), through the HTTP cache of
 * {@link CatalogEnv#http()} as the files of the catalogue are kept (prot/lip-catalog.7.scd, "Files"), and keeps the last one
 * read in memory. {@link Catalog#loaderDb()} gives the one of a catalogue.
 */
public final class LoaderDbClient {
    static {
        if (true) throw new UnsupportedOperationException();
    }

    public static final class Result {
        private Result() { throw new UnsupportedOperationException(); }

        public LoaderDb db() { throw new UnsupportedOperationException(); }

        public long fetchedAtMs() { throw new UnsupportedOperationException(); }

        public boolean stale() { throw new UnsupportedOperationException(); }

        public CatalogException error() { throw new UnsupportedOperationException(); }
    }

    /** The id whose file of the catalogue, the file of LeviLamina, the loader list is read from. */
    public static final String LEVILAMINA_ID = "github.com/LiteLDev/LeviLamina";

    public static final long REQUEST_TIMEOUT_MS = 10000L;

    /** How long a failed fetch is remembered: loads meanwhile answer without the network. */
    public static final long RETRY_AFTER_MS;

    /** A client of the file of LeviLamina of levimc.org. */
    public LoaderDbClient(CatalogEnv env) { throw new UnsupportedOperationException(); }

    /** A client of the file of LeviLamina of the catalogue whose files are below baseUrl. */
    public LoaderDbClient(CatalogEnv env, String baseUrl) { throw new UnsupportedOperationException(); }

    /** The loader list of the default catalogue ({@link Catalog#get()}). */
    public static LoaderDbClient get() { throw new UnsupportedOperationException(); }

    public Result cached() { throw new UnsupportedOperationException(); }

    public Result load(boolean refresh, Cancel c) throws CatalogException { throw new UnsupportedOperationException(); }

    /** The versions of LeviLamina the loader list has for the game of an instance {@code mcVersion}, in the order of the file. */
    public List<String> supportedVersions(String mcVersion, Cancel c) throws CatalogException { throw new UnsupportedOperationException(); }
}

// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.modconfig;

import com.google.gson.JsonElement;

import org.levimc.lip.host.Host;

import java.io.File;
import java.io.IOException;

/**
 * Where the schemas of a mod come from, and how they are read (prot/lip-tui.1.scd, "Schemas"). A schema is a file inside
 * the mod directory, or an https URL, which is fetched on every use and kept in a cache that serves when a
 * request fails. Anything else (another scheme, an absolute path, a reference with a colon) is not used.
 */
public final class SchemaSource {
    /** Gets the body of an https URL. */
    public interface Fetch {
        byte[] get(String url) throws IOException;
    }

    /** The reference a file writes: its schema member or key, or a Taplo-style directive of a TOML file. */
    public static final class Reference {
        private Reference() { throw new UnsupportedOperationException(); }

        public String value() { throw new UnsupportedOperationException(); }

        /** Whether it is the member or the key {@code $schema}, as opposed to a directive. */
        public boolean member() { throw new UnsupportedOperationException(); }
    }

    /** Bounds the body of a schema got from a URL. */
    public static final int MAX_SCHEMA_SIZE = 8 << 20;

    /** The directory of the cache of the host where the schemas that are https URLs are kept. */
    public static final String CACHE_DIR_NAME = "schemas";

    /**
     * @param modDir   the mod directory; the schemas that are files are inside it
     * @param fetch    gets an https URL; null forbids them
     * @param cacheDir keeps what {@code fetch} got (the {@code http-<hash>} entries), and serves when a request
     *                 fails; null means no cache
     */
    public SchemaSource(File modDir, Fetch fetch, File cacheDir) { throw new UnsupportedOperationException(); }

    /**
     * The schemas of the mod directory {@code modDirectory} (prot/lip-sdk.3.scd, "modconfig": {@code SchemaSource
     * { modDirectory, host }}): those that are https URLs are fetched with the transport of {@code host} and kept in
     * {@link #CACHE_DIR_NAME} of its cache directory.
     */
    public SchemaSource(File modDirectory, Host host) { throw new UnsupportedOperationException(); }

    /** The mod directory. */
    public File modDirectory() { throw new UnsupportedOperationException(); }

    /** The host whose transport and cache serve the https schemas; null for a source made of a {@link Fetch}. */
    public Host host() { throw new UnsupportedOperationException(); }

    /**
     * The schema reference that a file writes: for a JSON file, the string member {@code $schema} of its object;
     * for a TOML file, the first {@code #:schema} line of the comments that start it (as Taplo reads it), or else
     * the string key {@code $schema}. Null when the file writes none.
     */
    public static Reference writtenReference(String format, String text, JsonElement value) { throw new UnsupportedOperationException(); }

    /** The name of the schema found next to a file that writes no reference: {@code <stem>.schema.json}. */
    public static String defaultReference(String fileName) { throw new UnsupportedOperationException(); }
}

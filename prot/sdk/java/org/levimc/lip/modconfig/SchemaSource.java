// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.modconfig;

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

    /** Bounds the body of a schema got from a URL. */
    public static final int MAX_SCHEMA_SIZE = 8 << 20;

    /**
     * @param modDir   the mod directory; the schemas that are files are inside it
     * @param fetch    gets an https URL; null forbids them
     * @param cacheDir keeps what {@code fetch} got (the {@code http-<H>} entries of prot/lip-userspace.7.scd, "Cache"), and serves when a request
     *                 fails; null means no cache
     */
    public SchemaSource(File modDir, Fetch fetch, File cacheDir) { throw new UnsupportedOperationException(); }

    /**
     * The schemas of the mod directory {@code modDirectory} (prot/lip-sdk.3.scd, "modconfig": {@code SchemaSource
     * { modDirectory, host }}): those that are https URLs are fetched with the transport of {@code host} and kept in
     * its cache directory as {@code http-<H>} entries (prot/lip-userspace.7.scd, "Cache").
     */
    public SchemaSource(File modDirectory, Host host) { throw new UnsupportedOperationException(); }

    /** The mod directory. */
    public File modDirectory() { throw new UnsupportedOperationException(); }

    /** The host whose transport and cache serve the https schemas; null for a source made of a {@link Fetch}. */
    public Host host() { throw new UnsupportedOperationException(); }

    /** The name of the schema found next to a file that writes no reference: {@code <stem>.schema.json}. */
    public static String defaultReference(String fileName) { throw new UnsupportedOperationException(); }
}

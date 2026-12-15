// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.content;

import java.io.IOException;
import java.io.InputStream;
import java.util.Collection;

import com.google.gson.JsonObject;

/**
 * What checking a {@code .mcmod} found: its mod folder name, or why it cannot be installed. A {@code .mcmod} is a ZIP
 * archive of exactly what goes into {@code mods/<name>/}: its manifest.json is at the root, {@code <name>} is the
 * manifest's "name" (as lip installs an mcmod asset), its "type" is "preload-native" and its "entry" a .so file of it.
 * Its files are installed unchanged, so the manifest must already be one the launcher loads.
 */
public final class McmodCheck {
    private McmodCheck() { throw new UnsupportedOperationException(); }

    public static final String MANIFEST = "manifest.json";

    public static final String PRELOAD_NATIVE_TYPE = "preload-native";

    /** The mod folder name; null when the archive cannot be installed. */
    public final String modName;

    /** The path of its .so entry; null when the archive cannot be installed. */
    public final String entry;

    /** Its manifest.json; null when the archive cannot be installed. */
    public final JsonObject manifest;

    /** Why it cannot be installed; null when it can. */
    public final String problem;

    /** Checks a .mcmod read as a stream. */
    public static McmodCheck check(InputStream archive) throws IOException { throw new UnsupportedOperationException(); }

    /**
     * Checks the listing of a .mcmod (or of any ZIP archive or folder that may be one): {@code files} are its file
     * paths, '/'-separated, and {@code manifestBytes} its root manifest.json (null when it has none).
     */
    public static McmodCheck check(Collection<String> files, byte[] manifestBytes) { throw new UnsupportedOperationException(); }
}

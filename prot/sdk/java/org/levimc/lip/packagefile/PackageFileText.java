// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import com.google.gson.JsonObject;
import java.io.File;

/**
 * A {@code lip.toml} as the editor read it ({@link PackageFileStore#read}): its path, and, when it exists, its text and
 * its value as written ({@link TomlJson}), templates not rendered, and whether it starts with a byte order mark.
 */
public final class PackageFileText {
    public final File path;

    /** The text, without a byte order mark; null when the file does not exist. */
    public final String text;

    /** The value as written; null when the file does not exist. */
    public final JsonObject written;

    public final boolean bom;

    public PackageFileText(File path, String text, JsonObject written, boolean bom) { throw new UnsupportedOperationException(); }

    public boolean exists() { throw new UnsupportedOperationException(); }
}

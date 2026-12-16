// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import com.google.gson.JsonObject;

/**
 * Reads a {@code tooth.json} of format 1, 2 or 3 (lip v0.x) as the package file it stands for in an environment
 * (prot/lip-compatibility.7.scd, "tooth.json"). Formats 1 and 2 are first upgraded to format 3 as lip v0.37.0 does; a
 * format 3 file has its templates rendered with its own top-level members. Values are written as lip v0.37.0 writes
 * them back: dependency ranges as Semver.NET writes them ("^0.22.3" is "~0.22.3"), globs as DotNet.Glob writes them
 * ("[" is "[[]"). Failures are {@link IllegalArgumentException}: the archive is then not a package.
 */
public final class ToothCompat {
    private ToothCompat() { throw new UnsupportedOperationException(); }

    /** The name of the file. */
    public static final String FILE_NAME = "tooth.json";

    /** The package file (format 4) that {@code toothJson} stands for in (side, platform). */
    public static JsonObject derive(byte[] toothJson, String side, String platform, String tagVersion) { throw new UnsupportedOperationException(); }
}

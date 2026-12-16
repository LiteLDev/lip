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
 * Reads package files (prot/lip.toml.5.scd, prot/lip.schema.toml): {@code lip.toml} as TOML with its templates
 * rendered, or the package file that a {@code tooth.json} stands for in an environment
 * (prot/lip-compatibility.7.scd, "tooth.json"), validated. A file that is not valid is a
 * {@link PackageFormatException}.
 */
public final class PackageFileParser {
    static {
        if (true) throw new UnsupportedOperationException();
    }

    private PackageFileParser() { throw new UnsupportedOperationException(); }

    /** The name of the package file in the root of a package. */
    public static final String FILE_NAME = "lip.toml";

    /** The key of the format of a package file, and the format of those this SDK reads and writes. */
    public static final String FORMAT_KEY = "format";

    public static final int FORMAT = 4;

    public static final String SIDE_SERVER = "server";

    public static final String SIDE_CLIENT = "client";

    /** The virtual dependency that marks the entry of a modpack, and its only value (prot/lip.toml.5.scd, "Keys"). */
    public static final String MODPACK_KEY = "@modpack";

    public static final String MODPACK_RANGE = "*";

    /** Why an entry, or the state file, is invalid when it uses the keys of lip before v0.40 (as lip words it). */
    public static final String OLD_KEYS_REASON;

    /** Reads a {@code lip.toml}: TOML, then its templates rendered with its top-level members, then validated. */
    public static PackageDocument parseToml(byte[] data) { throw new UnsupportedOperationException(); }

    /**
     * Reads the package file that the {@code tooth.json} {@code toothJson} stands for in the environment (side,
     * platform); {@code tagVersion} (or null) is the version of the tag of a git archive.
     */
    public static PackageDocument parseToothJson(byte[] toothJson, String side, String platform, String tagVersion) { throw new UnsupportedOperationException(); }

    /** Validates the JSON value of a package file whose templates are rendered (as the state file records it). */
    public static PackageDocument parse(JsonObject json) { throw new UnsupportedOperationException(); }

    /** Null when {@code data} is a valid {@code lip.toml}, else why not (as lip words it). */
    public static String check(byte[] data) { throw new UnsupportedOperationException(); }

    /** Whether {@code platform} is a platform: a runtime identifier without wildcards. */
    public static boolean isPlatform(String platform) { throw new UnsupportedOperationException(); }

    /** Whether an entry or a state file uses the keys of lip before v0.40: "runtime", or a side as "platform". */
    public static boolean usesOldKeys(JsonObject o) { throw new UnsupportedOperationException(); }

    /** Whether a key of "deps" is a virtual dependency: it starts with "@" and names no package. */
    public static boolean isVirtualDependency(String key) { throw new UnsupportedOperationException(); }

    /** Null when a member of "deps" with a virtual key is valid, else why not. */
    public static String checkVirtualDependency(String key, String range) { throw new UnsupportedOperationException(); }

    /** Null when "id" or "id#variant" (a name without '/' expanded already) is a dependency key, else why not. */
    public static String checkDependencyKey(String key) { throw new UnsupportedOperationException(); }

    /**
     * Null when {@code src} is a valid {@code src} of an embedded asset: a path of the file form of "Places"
     * (prot/lip.toml.5.scd), with none of '*', '?' and '[', not empty and not ending with '/'; else why not.
     */
    public static String checkSrc(String src) { throw new UnsupportedOperationException(); }

    /**
     * Whether {@code path} is a path of "Places" (prot/lip.toml.5.scd): it does not start with '/' or with an ASCII
     * letter and ':', and contains no "//", no '\\' and no ".." segment.
     */
    public static boolean isPath(String path) { throw new UnsupportedOperationException(); }

    /** Null when (src, dest) is a valid member of place (prot/lip.toml.5.scd, "Places"), else why not. */
    public static String checkPlace(String src, String dest) { throw new UnsupportedOperationException(); }
}

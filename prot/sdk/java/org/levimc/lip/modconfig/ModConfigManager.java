// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.modconfig;

import java.io.File;
import java.util.List;

import okhttp3.OkHttpClient;

/** What a launcher needs of the configuration files of a mod: which there are, and a service to edit them. */
public final class ModConfigManager {
    private ModConfigManager() { throw new UnsupportedOperationException(); }

    public static final String CONFIG_DIR_NAME = "config";

    /** The configuration files of a mod directory, as relative paths. */
    public static List<String> listFiles(File modRoot) { throw new UnsupportedOperationException(); }

    public static boolean hasEditableConfig(File modRoot) { throw new UnsupportedOperationException(); }

    /**
     * A service for the mod directory {@code modRoot}; schemas that are https URLs are fetched with {@code client}
     * ({@code SchemaFetch#https}) and cached in {@code schemaCacheDir}, such as {@code schemas} in the cache directory
     * of the launcher.
     */
    public static ModConfigService open(OkHttpClient client, File schemaCacheDir, File modRoot) { throw new UnsupportedOperationException(); }
}

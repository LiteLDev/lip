package org.levimc.lip.modconfig;

import java.io.File;
import java.util.List;

import okhttp3.OkHttpClient;

/** What a launcher needs of the configuration files of a mod: which there are, and a service to edit them. */
public final class ModConfigManager {
    public static final String CONFIG_DIR_NAME = ConfigFiles.CONFIG_DIR_NAME;

    private ModConfigManager() {
    }

    /** The configuration files of a mod directory, as relative paths. */
    public static List<String> listFiles(File modRoot) {
        return ConfigFiles.list(modRoot);
    }

    public static boolean hasEditableConfig(File modRoot) {
        return !listFiles(modRoot).isEmpty();
    }

    /**
     * A service for the mod directory {@code modRoot}; schemas that are https URLs are fetched with {@code client}
     * ({@link SchemaFetch#https}) and cached in {@code schemaCacheDir}, such as {@code schemas} in the cache directory
     * of the launcher.
     */
    public static ModConfigService open(OkHttpClient client, File schemaCacheDir, File modRoot) {
        return new ModConfigService(new SchemaSource(modRoot, SchemaFetch.https(client), schemaCacheDir));
    }
}

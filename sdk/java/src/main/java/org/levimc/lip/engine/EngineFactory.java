package org.levimc.lip.engine;

import okhttp3.OkHttpClient;

import java.io.File;

/**
 * The operations of the module engine (lip-sdk(3), "engine"): opening an {@link Engine} on a workspace, and reading a
 * local path. The {@code Host} of lip-sdk(3) is given to the engine by its setters ({@link Engine#gameProvider},
 * {@link Engine#commandRunner}, {@link Engine#confirmer}) and by the {@code Reporter} of each operation; the
 * configuration and cache directories ({@link Config}) and the HTTP client are given here.
 */
public final class EngineFactory {
    private EngineFactory() {
    }

    /** An engine for the workspace {@code workspace} in the environment of {@code options}. */
    public static Engine open(File workspace, EngineOptions options, Config config, OkHttpClient client) {
        if (options.platform() == null || options.platform().isEmpty()) {
            throw new IllegalArgumentException("EngineOptions.platform is not set");
        }
        return new Engine(workspace, config, client, options.platform(), options.githubProxy(), options.bedrockLayout())
                .side(options.side()).legacyRoleVariants(options.legacyRoleVariants());
    }

    /**
     * Reads the local path {@code path} (lip-package(7), "Local paths", "Content packages"; lip-sdk(3),
     * {@code engine.readLocal}): a LeviMC package, or content as its content package with an entry for (side,
     * platform). {@code LOCAL_NOT_FOUND} when it names nothing, {@code LOCAL_NOT_A_PACKAGE} when it names no package,
     * {@code INVALID_PACKAGE} when its package file is not valid.
     */
    public static LocalPackage readLocal(File path, String side, String platform) throws PackageException {
        return Engine.readLocal(path, side, platform);
    }
}

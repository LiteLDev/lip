package org.levimc.lip.engine;

import org.levimc.lip.Cancel;
import org.levimc.lip.host.Environment;
import org.levimc.lip.host.Host;

import okhttp3.OkHttpClient;
import okhttp3.Request;

import java.io.File;

/**
 * The operations of the module engine (lip-sdk(3), "engine"): opening an {@link Engine} on a workspace, and reading a
 * local path.
 */
public final class EngineFactory {
    private EngineFactory() {
    }

    /**
     * An engine for the workspace {@code workspace} in the environment of {@code options}, with the interfaces of
     * {@code host} (lip-sdk(3), {@code engine.open}). Its configuration and cache directories are those of
     * {@code Environment.configDir()} and {@code Environment.cacheDir()} of {@code host}. It sends every HTTP request
     * through {@code Environment.transport()}, with the User-Agent {@code Environment.userAgent()}, or
     * {@code git/2.0 (<appName>)} for git (lip-sdk(3), "Host interfaces"). A non-empty
     * {@code Environment.appName()} sets the app name of the whole process ({@code Host.setAppName}): the messages of
     * every engine and module of the SDK use it from then on, not only those of this engine.
     * {@link IllegalArgumentException} when {@code options} sets no platform or an unknown side.
     */
    public static Engine open(File workspace, EngineOptions options, Host host) {
        if (options.platform() == null || options.platform().isEmpty()) {
            throw new IllegalArgumentException("EngineOptions.platform is not set");
        }
        Environment env = host.environment();
        String appName = env.appName();
        if (appName != null && !appName.trim().isEmpty()) Host.setAppName(appName);
        String userAgent = env.userAgent();
        OkHttpClient http = env.transport().newBuilder().addInterceptor(chain -> {
            Request r = chain.request();
            if (r.header("User-Agent") != null) return chain.proceed(r);
            // The git requests of the engine carry Git-Protocol (engine.Git).
            String ua = r.header("Git-Protocol") != null ? "git/2.0 (" + Host.appName() + ")" : userAgent;
            return chain.proceed(ua == null || ua.isEmpty() ? r : r.newBuilder().header("User-Agent", ua).build());
        }).build();
        return new Engine(workspace, new Config(env.configDir(), env.cacheDir()), http, options.platform(),
                options.githubProxy(), options.bedrockLayout())
                .side(options.side()).legacyRoleVariants(options.legacyRoleVariants())
                .gameProvider(host.gameProvider()).commandRunner(host.commandRunner())
                .confirmer(host.confirmer()).reporter(host.reporter());
    }

    /**
     * Reads the local path {@code path} (lip-package(7), "Local paths", "Content packages"; lip-sdk(3),
     * {@code engine.readLocal}): a LeviMC package, or content as its content package with an entry for (side,
     * platform). {@code LOCAL_NOT_FOUND} when it names nothing, {@code LOCAL_NOT_A_PACKAGE} when it names no package,
     * {@code INVALID_PACKAGE} when its package file is not valid.
     */
    public static LocalPackage readLocal(File path, String side, String platform, Cancel cancel)
            throws PackageException {
        cancel.check();
        return Engine.readLocal(path, side, platform);
    }
}

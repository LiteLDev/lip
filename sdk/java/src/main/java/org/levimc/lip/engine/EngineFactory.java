package org.levimc.lip.engine;

import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Environment;
import org.levimc.lip.host.Host;
import org.levimc.lip.internal.GithubProxyCore;
import org.levimc.lip.internal.HostInternals;

import okhttp3.OkHttpClient;
import okhttp3.Request;

import java.io.File;

/** Operations of the module {@code engine} (prot/lip-sdk.3.scd, "engine"). */
public final class EngineFactory {
    private EngineFactory() {
    }

    public static Engine open(File workspace, EngineOptions options, Host host) throws LipException {
        if (workspace == null) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, "workspace is required");
        }
        if (options == null || options.platform() == null || options.platform().isEmpty()) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, "EngineOptions.platform is not set");
        }
        if (!Manifest.SIDE_CLIENT.equals(options.side()) && !Manifest.SIDE_SERVER.equals(options.side())) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT,
                    "the side is \"server\" or \"client\", not \"" + options.side() + "\"");
        }
        if (options.githubProxy() != null && !options.githubProxy().isEmpty()
                && !GithubProxyCore.isValid(options.githubProxy())) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_GITHUB_PROXY,
                    "invalid github_proxy: " + options.githubProxy());
        }
        if (host == null) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, "host is required");
        }
        Environment env = host.environment();
        String appName = env.appName();
        if (appName != null && !appName.trim().isEmpty()) HostInternals.setAppName(appName);
        String effectiveAppName = appName != null && !appName.trim().isEmpty() ? appName.trim() : HostInternals.appName();
        String userAgent = env.userAgent();
        OkHttpClient http = env.transport().newBuilder().addInterceptor(chain -> {
            Request r = chain.request();
            if (r.header("User-Agent") != null) return chain.proceed(r);
            String ua = r.header("Git-Protocol") != null ? "git/2.0 (" + effectiveAppName + ")" : userAgent;
            return chain.proceed(ua == null || ua.isEmpty() ? r : r.newBuilder().header("User-Agent", ua).build());
        }).build();
        Engine engine = new Engine(workspace, new Config(env.configDir(), env.cacheDir()), http, options.platform(),
                options.githubProxy(), options.bedrockLayout(), host)
                .side(options.side()).legacyRoleVariants(options.legacyRoleVariants())
                .gameProvider(host.gameProvider()).commandRunner(host.commandRunner())
                .confirmer(host.confirmer()).reporter(host.reporter());
        if (options.curseForgeApiKey() != null && !options.curseForgeApiKey().isEmpty()) {
            String key = options.curseForgeApiKey();
            engine.curseForge(url -> {
                Request req = new Request.Builder().url(url)
                        .header("x-api-key", key)
                        .header("Accept", "application/json")
                        .build();
                try (okhttp3.Response resp = http.newCall(req).execute()) {
                    if (!resp.isSuccessful()) {
                        throw new java.io.IOException("CurseForge answered HTTP " + resp.code());
                    }
                    return resp.body() != null ? resp.body().bytes() : new byte[0];
                }
            });
        }
        return engine;
    }

    public static LocalPackage readLocal(File path, String side, String platform, Cancel cancel) throws LipException {
        if (cancel != null) cancel.check();
        if (!Manifest.SIDE_CLIENT.equals(side) && !Manifest.SIDE_SERVER.equals(side)) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT,
                    "the side is \"server\" or \"client\", not \"" + side + "\"");
        }
        return Engine.readLocal(path, side, platform);
    }
}

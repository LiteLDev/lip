package org.levimc.lip.internal.engine;

import org.levimc.lip.Cancel;
import org.levimc.lip.Config;
import org.levimc.lip.Environment;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.Host;
import org.levimc.lip.LipException;
import org.levimc.lip.Profile;
import org.levimc.lip.internal.GithubProxyCore;
import org.levimc.lip.internal.HostInternals;
import org.levimc.lip.internal.sources.GitRemoteClient;

import okhttp3.OkHttpClient;
import okhttp3.Request;

import java.io.File;
import java.net.URI;
import java.util.List;
import java.util.Map;

/**
 * The engines of one {@link org.levimc.lip.Lip}: a checked host, an engine of it for each call, and what the last plan
 * read. Safe for concurrent use.
 */
public final class Engines {
    private final Host host;
    private final OkHttpClient http;
    private final String appName, githubProxy;
    private final boolean ignoreScripts;
    private final PlannedTags plannedTags = new PlannedTags();

    /** Fails as protocol/lip-sdk.3.scd, "Host" says when {@code host} is not valid. */
    public Engines(Host host) throws LipException {
        require(host != null, "the host is missing");
        Environment env = host.environment();
        require(env != null, "Host.environment is missing");
        Profile profile = host.profile();
        require(profile != null, "Host.profile is missing");
        require(env.cacheDir() != null && !env.cacheDir().getPath().isEmpty(), "Environment.cacheDir is not set");
        require(env.transport() != null, "Environment.transport is missing");
        require(Manifest.SIDE_CLIENT.equals(profile.side()) || Manifest.SIDE_SERVER.equals(profile.side()),
                "Profile.side is \"server\" or \"client\", not \"" + profile.side() + "\"");
        require(!profile.platform().isEmpty(), "Profile.platform is not set");
        Config config = host.config();
        this.githubProxy = config == null ? "" : config.githubProxy();
        if (!GithubProxyCore.isValid(githubProxy)) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_GITHUB_PROXY, "Config.githubProxy is not a valid github_proxy:"
                    + " give a URL prefix like https://example.com/, or \"\" to reach GitHub directly");
        }
        this.host = host;
        this.ignoreScripts = config != null && config.ignoreScripts();
        String name = env.appName().trim();
        this.appName = name.isEmpty() ? HostInternals.DEFAULT_APP_NAME : name;
        String userAgent = env.userAgent(), gitUserAgent = gitUserAgent();
        this.http = env.transport().newBuilder().addInterceptor(chain -> {
            Request r = chain.request();
            if (r.header("User-Agent") != null) return chain.proceed(r);
            String ua = r.header("Git-Protocol") != null ? gitUserAgent : userAgent;
            return chain.proceed(ua.isEmpty() ? r : r.newBuilder().header("User-Agent", ua).build());
        }).build();
    }

    private static void require(boolean valid, String message) throws LipException {
        if (!valid) throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, message);
    }

    private String gitUserAgent() {
        return "git/2.0 (" + appName + ")";
    }

    /** An engine for one operation on {@code workspace}. */
    public Engine of(File workspace) throws LipException {
        require(workspace != null, "the workspace is missing");
        return engine(workspace);
    }

    /** An engine for the operations that need no workspace. */
    public Engine withoutWorkspace() {
        return engine(null);
    }

    private Engine engine(File workspace) {
        Profile profile = host.profile();
        return new Engine(workspace, new Cache(host.environment().cacheDir()), http, profile.platform(), githubProxy)
                .plannedTags(plannedTags)
                .appName(appName)
                .ignoreScripts(ignoreScripts)
                .side(profile.side())
                .concurrent(profile.concurrent())
                .legacyRoleVariants(profile.legacyRoleVariants())
                .protectedDirs(profile.protectedDirs())
                .gameProvider(host.gameProvider())
                .commandRunner(host.commandRunner())
                .confirmer(host.confirmer())
                .reporter(host.reporter())
                .assetHandler(host.assetHandler())
                .sourceProvider(host.sourceProvider());
    }

    /** The refs of the repository at {@code url} that start with one of {@code prefixes}, with their commits. */
    public Map<String, String> listRefs(URI url, List<String> prefixes, Cancel cancel) throws LipException {
        require(url != null && prefixes != null, "the URL or the prefixes of the refs are missing");
        return new GitRemoteClient(host.environment().transport(), githubProxy, gitUserAgent()).listRefs(url, prefixes, cancel);
    }
}

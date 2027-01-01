// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip;

/**
 * The settings of the user that the SDK follows: {@link #githubProxy()} is a github_proxy value, "" being direct;
 * with {@link #ignoreScripts()} no hook command runs.
 */
public final class Config {
    public Config(String githubProxy, boolean ignoreScripts) { throw new UnsupportedOperationException(); }

    public String githubProxy() { throw new UnsupportedOperationException(); }

    public boolean ignoreScripts() { throw new UnsupportedOperationException(); }
}

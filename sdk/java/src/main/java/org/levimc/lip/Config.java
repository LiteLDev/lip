package org.levimc.lip;

import java.util.Objects;

/** The settings of the user that the SDK follows (protocol/lip-sdk.3.scd, "Host"). */
public final class Config {
    private final String githubProxy;
    private final boolean ignoreScripts;

    public Config(String githubProxy, boolean ignoreScripts) {
        this.githubProxy = githubProxy == null ? "" : githubProxy;
        this.ignoreScripts = ignoreScripts;
    }

    /** How GitHub requests are sent, a {@code github_proxy} value (config.toml(5)); "" is direct. */
    public String githubProxy() { return githubProxy; }

    /** Whether no hook command runs, as with {@link OperationOptions#ignoreScripts()}. */
    public boolean ignoreScripts() { return ignoreScripts; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof Config)) return false;
        Config other = (Config) o;
        return githubProxy.equals(other.githubProxy) && ignoreScripts == other.ignoreScripts;
    }

    @Override
    public int hashCode() {
        return Objects.hash(githubProxy, ignoreScripts);
    }
}

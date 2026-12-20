package org.levimc.lip.packagefile;

import java.util.List;

/** The hook commands of an entry (protocol/lip.toml.5.scd, "Keys"); a list is empty when the entry has none. */
public final class Hooks {
    private final List<String> preInstall;
    private final List<String> postInstall;
    private final List<String> preUninstall;
    private final List<String> postUninstall;

    public Hooks(List<String> preInstall, List<String> postInstall, List<String> preUninstall, List<String> postUninstall) {
        this.preInstall = preInstall == null ? java.util.Collections.emptyList() : java.util.Collections.unmodifiableList(new java.util.ArrayList<>(preInstall));
        this.postInstall = postInstall == null ? java.util.Collections.emptyList() : java.util.Collections.unmodifiableList(new java.util.ArrayList<>(postInstall));
        this.preUninstall = preUninstall == null ? java.util.Collections.emptyList() : java.util.Collections.unmodifiableList(new java.util.ArrayList<>(preUninstall));
        this.postUninstall = postUninstall == null ? java.util.Collections.emptyList() : java.util.Collections.unmodifiableList(new java.util.ArrayList<>(postUninstall));
    }

    public List<String> preInstall() {
        return preInstall;
    }

    public List<String> postInstall() {
        return postInstall;
    }

    public List<String> preUninstall() {
        return preUninstall;
    }

    public List<String> postUninstall() {
        return postUninstall;
    }

    @java.lang.Override
    public boolean equals(Object o) {
        if (!(o instanceof Hooks)) return false;
        Hooks other = (Hooks) o;
        return java.util.Objects.equals(preInstall, other.preInstall) && java.util.Objects.equals(postInstall, other.postInstall) && java.util.Objects.equals(preUninstall, other.preUninstall) && java.util.Objects.equals(postUninstall, other.postUninstall);
    }

    @java.lang.Override
    public int hashCode() {
        return java.util.Objects.hash(preInstall, postInstall, preUninstall, postUninstall);
    }

    @java.lang.Override
    public String toString() {
        return "Hooks{" + "preInstall=" + preInstall + ", " + "postInstall=" + postInstall + ", " + "preUninstall=" + preUninstall + ", " + "postUninstall=" + postUninstall + "}";
    }
}

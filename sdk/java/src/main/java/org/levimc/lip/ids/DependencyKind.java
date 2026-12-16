package org.levimc.lip.ids;

/** The kind of a key of "deps" (lip-package(7), "Dependency kinds"); {@link Dependency#classify} tells it. */
public enum DependencyKind {
    /** A package to resolve and install. */
    NORMAL,
    /**
     * The game of the workspace: {@code github.com/LiteLDev/minecraft}, or its legacy alias {@code github.com/LiteLDev/bds};
     * satisfied by the game the host reports, never resolved from a repository.
     */
    VIRTUAL,
    /** {@code @modpack}: marks the package as a modpack, and is never resolved. */
    FAKE
}

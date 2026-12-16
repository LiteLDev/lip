package org.levimc.lip.engine;

import java.io.File;

/** A package read from a local path (lip-sdk(3), {@code LocalPackage}), which {@link Engine#store} keeps. */
public final class LocalPackage {
    /** The package is a LeviMC package (lip.toml or tooth.json, or a local package file), not content. */
    public static final String PACKAGE = "package";

    private final String id, version;

    /** The id of the package. */
    public String id() {
        return id;
    }

    /** The version of the package. */
    public String version() {
        return version;
    }

    private final String name;

    /** Its {@code info.name}: the mod name, the pack name, the level or file name; or null. */
    public String name() {
        return name;
    }

    private final String type;

    /** {@code "mcmod"}, {@code "mcpack"}, {@code "mcaddon"}, {@code "mcworld"}, or {@link #PACKAGE}. */
    public String type() {
        return type;
    }

    /** Its package file: the lip.toml of a content package; of a LeviMC package, its lip.toml, else its tooth.json. */
    private final byte[] manifest;
    final File path;
    final String side, platform;

    LocalPackage(String id, String version, String name, String type, byte[] manifest, File path, String side,
                 String platform) {
        this.id = id;
        this.version = version;
        this.name = name;
        this.type = type;
        this.manifest = manifest;
        this.path = path;
        this.side = side;
        this.platform = platform;
    }

    /** A copy of the bytes of its package file. */
    public byte[] manifest() {
        return manifest.clone();
    }
}

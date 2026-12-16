package org.levimc.lip.packagefile;

import com.google.gson.JsonObject;

import java.io.File;

/**
 * A {@code lip.toml} as the editor read it ({@link PackageFileStore#read}): its path, and, when it exists, its text and
 * its value as written ({@link TomlJson}), templates not rendered, and whether it starts with a byte order mark.
 */
public final class PackageFileText {
    public final File path;

    /** The text, without a byte order mark; null when the file does not exist. */
    public final String text;

    /** The value as written; null when the file does not exist. */
    public final JsonObject written;

    public final boolean bom;

    public PackageFileText(File path, String text, JsonObject written, boolean bom) {
        this.path = path;
        this.text = text;
        this.written = written;
        this.bom = bom;
    }

    public boolean exists() {
        return text != null;
    }
}

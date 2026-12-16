package org.levimc.lip.packagefile;

/**
 * What the editor writes to {@code lip.toml} ({@link PackageFileStore#update}): the text, whether it keeps the text of
 * the file that was read, its comments among it, where the values did not change, and whether it changed anything.
 */
public final class PackageFileUpdate {
    public final String text;

    public final boolean keepsText;

    public final boolean changed;

    public PackageFileUpdate(String text, boolean keepsText, boolean changed) {
        this.text = text;
        this.keepsText = keepsText;
        this.changed = changed;
    }
}

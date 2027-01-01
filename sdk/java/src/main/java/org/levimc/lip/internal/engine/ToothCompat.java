package org.levimc.lip.internal.engine;

import com.google.gson.JsonObject;

/** A tooth.json read as the package file it stands for: {@link org.levimc.lip.internal.pkgfile.ToothCompat}. */
final class ToothCompat {
    static final String FILE = org.levimc.lip.internal.pkgfile.ToothCompat.FILE_NAME;

    private ToothCompat() {
    }

    static JsonObject derive(byte[] toothJson, String side, String platform, String tagVersion) {
        return org.levimc.lip.internal.pkgfile.ToothCompat.derive(toothJson, side, platform, tagVersion);
    }
}

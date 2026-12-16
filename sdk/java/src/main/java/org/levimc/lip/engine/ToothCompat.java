package org.levimc.lip.engine;

import com.google.gson.JsonObject;

/** A tooth.json read as the package file it stands for: {@link org.levimc.lip.packagefile.ToothCompat}. */
final class ToothCompat {
    static final String FILE = org.levimc.lip.packagefile.ToothCompat.FILE_NAME;

    private ToothCompat() {
    }

    static JsonObject derive(byte[] toothJson, String side, String platform, String tagVersion) {
        return org.levimc.lip.packagefile.ToothCompat.derive(toothJson, side, platform, tagVersion);
    }
}

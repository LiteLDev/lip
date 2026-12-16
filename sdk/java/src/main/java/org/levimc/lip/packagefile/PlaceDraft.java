package org.levimc.lip.packagefile;

import com.google.gson.JsonObject;

/** A member of {@code place} of an {@link AssetDraft}: src and dest. */
public final class PlaceDraft {
    public String src = "";

    public String dest = "";

    /** The member as it was read; null for a new one. */
    public JsonObject source;

    public PlaceDraft() {
    }

    public PlaceDraft(String src, String dest) {
        this.src = src;
        this.dest = dest;
    }
}

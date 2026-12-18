package org.levimc.lip.modpack;

import java.util.Objects;

/** Directory overrides for {@link Modpack#plan} (prot/lip-sdk.3.scd, "modpack"). */
public final class PlanOptions {
    private final String behaviorPacks;
    private final String resourcePacks;
    private final String skinPacks;
    private final String worlds;

    public PlanOptions(String behaviorPacks, String resourcePacks, String skinPacks, String worlds) {
        this.behaviorPacks = behaviorPacks == null ? "" : behaviorPacks;
        this.resourcePacks = resourcePacks == null ? "" : resourcePacks;
        this.skinPacks = skinPacks == null ? "" : skinPacks;
        this.worlds = worlds == null ? "" : worlds;
    }

    public String behaviorPacks() { return behaviorPacks; }
    public String resourcePacks() { return resourcePacks; }
    public String skinPacks() { return skinPacks; }
    public String worlds() { return worlds; }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof PlanOptions)) return false;
        PlanOptions p = (PlanOptions) o;
        return behaviorPacks.equals(p.behaviorPacks) && resourcePacks.equals(p.resourcePacks)
                && skinPacks.equals(p.skinPacks) && worlds.equals(p.worlds);
    }

    @Override
    public int hashCode() {
        return Objects.hash(behaviorPacks, resourcePacks, skinPacks, worlds);
    }
}

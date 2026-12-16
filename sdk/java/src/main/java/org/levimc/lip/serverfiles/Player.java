package org.levimc.lip.serverfiles;

/** A player of {@code allowlist.json} or {@code permissions.json} (lip-sdk(3), "serverfiles"). */
public final class Player {
    private final String name;
    private final String xuid;
    private final String permission;

    /** A player; {@code xuid} and {@code permission} may be null. */
    public Player(String name, String xuid, String permission) {
        this.name = name;
        this.xuid = xuid;
        this.permission = permission;
    }

    /** The name of the player. */
    public String name() {
        return name;
    }

    /** Its xuid; null when unknown. */
    public String xuid() {
        return xuid;
    }

    /** Its permission in {@code permissions.json}: "operator", "member" or "visitor"; null for none. */
    public String permission() {
        return permission;
    }
}

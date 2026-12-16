// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.serverfiles;

import java.util.List;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;

/**
 * allowlist.json and permissions.json of the server (prot/lip-tui.1.scd, "Configuration"): arrays of objects, read as
 * [] when the file does not exist. Pure text: reading and writing the files is the caller's.
 */
public final class PlayerLists {
    static {
        if (true) throw new UnsupportedOperationException();
    }

    private PlayerLists() { throw new UnsupportedOperationException(); }

    public static final String ALLOWLIST_FILE_NAME = "allowlist.json";

    public static final String PERMISSIONS_FILE_NAME = "permissions.json";

    /** The permissions a player of permissions.json may have: operator, member and visitor. */
    public static final List<String> PERMISSIONS;

    /**
     * Reads one of the lists, which may hold comments and trailing commas; null text is a file that does not exist.
     * Throws JsonParseException when it is not JSON or not an array.
     */
    public static JsonArray parse(String text) { throw new UnsupportedOperationException(); }

    /** The text of a list as the file holds it, ending with a line break. */
    public static String serialize(JsonArray list) { throw new UnsupportedOperationException(); }

    /** Adds a player to the allowlist, as the server writes one; an empty {@code xuid} is left out. */
    public static void allow(JsonArray allowlist, String name, String xuid) { throw new UnsupportedOperationException(); }

    /**
     * Gives a player a permission: changes the entry with the xuid, or adds one. Throws IllegalArgumentException when
     * {@code permission} is not one of {@link #PERMISSIONS}, or {@code xuid} is null or empty.
     */
    public static void setPermission(JsonArray permissions, String xuid, String permission) { throw new UnsupportedOperationException(); }

    /** The string member of an entry; "" when it has none. */
    public static String text(JsonElement entry, String member) { throw new UnsupportedOperationException(); }
}

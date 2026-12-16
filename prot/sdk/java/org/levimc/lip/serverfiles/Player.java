// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.serverfiles;

/** A player of {@code allowlist.json} or {@code permissions.json} (prot/lip-sdk.3.scd, "serverfiles"). */
public final class Player {
    /** A player; {@code xuid} and {@code permission} may be null. */
    public Player(String name, String xuid, String permission) { throw new UnsupportedOperationException(); }

    /** The name of the player. */
    public String name() { throw new UnsupportedOperationException(); }

    /** Its xuid; null when unknown. */
    public String xuid() { throw new UnsupportedOperationException(); }

    /** Its permission in {@code permissions.json}: "operator", "member" or "visitor"; null for none. */
    public String permission() { throw new UnsupportedOperationException(); }
}

// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.serverfiles;

import java.util.Collections;
import java.util.List;

/** The type of a property of server.properties: its kind, its choices and its bounds, as its comment says. */
public final class PropertyType {
    /** What a value may be. */
    public enum Kind {
        /** "true" or "false". */
        BOOLEAN,
        /** One of the choices. */
        CHOICE,
        /** An integer, between {@link #min()} and {@link #max()} when they are given. */
        INTEGER,
        /** Any text of one line. */
        TEXT,
    }

    /** Any text. */
    public static final PropertyType TEXT = new PropertyType(Kind.TEXT, Collections.<String>emptyList(), null, null);

    /** The key of the property that has this type ({@link ServerFiles#PROPERTIES}); "" for a type of no key. */
    public String key() { throw new UnsupportedOperationException(); }

    /** The type as prot/lip-sdk.3.scd names it: "bool", "enum", "int" or "string". */
    public String type() { throw new UnsupportedOperationException(); }

    /** The values of an "enum" and of a "bool" ({@link #choices()}). */
    public List<String> values() { throw new UnsupportedOperationException(); }

    public Kind kind() { throw new UnsupportedOperationException(); }

    /** The values of a {@link Kind#CHOICE}, and "true" and "false" for a {@link Kind#BOOLEAN}; else empty. */
    public List<String> choices() { throw new UnsupportedOperationException(); }

    /** The least value of an {@link Kind#INTEGER}; null for none. */
    public Long min() { throw new UnsupportedOperationException(); }

    /** The greatest value of an {@link Kind#INTEGER}; null for none. */
    public Long max() { throw new UnsupportedOperationException(); }

    public PropertyType(Kind kind, List<String> choices, Long min, Long max) { throw new UnsupportedOperationException(); }

    /** The type of the property {@code key}. */
    public PropertyType(String key, Kind kind, List<String> choices, Long min, Long max) { throw new UnsupportedOperationException(); }

    /** Why {@code value} is not a value of this type, in English; null when it is one. */
    public String check(String value) { throw new UnsupportedOperationException(); }
}

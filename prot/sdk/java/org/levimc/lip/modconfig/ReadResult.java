// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.modconfig;

/** Result of {@link ModConfig#read}: {@link #format()} is "json" or "toml". */
public final class ReadResult {
    public ReadResult(String format, Node value, String schemaRef, String schemaError, Report report) { throw new UnsupportedOperationException(); }

    public String format() { throw new UnsupportedOperationException(); }

    public Node value() { throw new UnsupportedOperationException(); }

    public String schemaRef() { throw new UnsupportedOperationException(); }

    public String schemaError() { throw new UnsupportedOperationException(); }

    public Report report() { throw new UnsupportedOperationException(); }
}

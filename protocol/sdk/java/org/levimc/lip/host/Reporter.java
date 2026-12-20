// The normative public API of the lip SDK for Java (sdk/java): every item of protocol/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (protocol/lip-protocol.7.scd). Behaviour is defined by the pages of protocol/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.host;

/** Receives user-facing messages and progress records (protocol/lip-sdk.3.scd, "Host interfaces"). Thread-safe. */
public interface Reporter {
    void info(String message);

    void success(String message);

    void warning(String message);

    void error(String message);

    void progress(Progress record);
}

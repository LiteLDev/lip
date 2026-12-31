// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

/** Receives user-facing messages and progress records. Thread-safe. */
public interface Reporter {
    void info(String message);

    void success(String message);

    void warning(String message);

    void error(String message);

    void progress(Progress record);
}

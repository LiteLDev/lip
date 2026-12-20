package org.levimc.lip.host;

/** Receives user-facing messages and progress records (protocol/lip-sdk.3.scd, "Host interfaces"). Thread-safe. */
public interface Reporter {
    void info(String message);

    void success(String message);

    void warning(String message);

    void error(String message);

    void progress(Progress record);
}

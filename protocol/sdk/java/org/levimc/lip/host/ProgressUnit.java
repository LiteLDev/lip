// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

/** Unit counted by a {@link Progress} record. */
public enum ProgressUnit {
    PACKAGES,
    OBJECTS,
    BLOBS,
    BYTES,
    FILES,
    COMMANDS;
}

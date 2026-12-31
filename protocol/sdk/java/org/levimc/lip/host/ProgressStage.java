// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

/** Stage of a {@link Progress} record. */
public enum ProgressStage {
    TASK,
    RESOLVE,
    GIT_FETCH,
    DOWNLOAD,
    EXTRACT,
    PLACE,
    SCRIPTS,
    REMOVE,
    CACHE_CLEAN;
}

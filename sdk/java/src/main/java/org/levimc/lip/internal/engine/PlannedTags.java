package org.levimc.lip.internal.engine;

import java.io.File;
import java.util.Collections;
import java.util.Map;

/**
 * The tag lists that the last plan read, for the operation that follows it on the same workspace. Operations on other
 * workspaces neither use nor consume them.
 */
final class PlannedTags {
    private static final long LIFETIME_NANOS = 60L * 1000000000L;

    private String workspace;
    private Map<String, Object> tags;
    private long plannedAt;

    /** Gives the tag lists kept for the workspace {@code root}, once; none when they are too old. */
    synchronized Map<String, Object> take(File root) {
        if (tags == null || !key(root).equals(workspace)) return Collections.emptyMap();
        Map<String, Object> taken = tags;
        tags = null;
        return System.nanoTime() - plannedAt > LIFETIME_NANOS ? Collections.<String, Object>emptyMap() : taken;
    }

    synchronized void keep(File root, Map<String, Object> read) {
        if (read.isEmpty()) return;
        workspace = key(root);
        tags = read;
        plannedAt = System.nanoTime();
    }

    private static String key(File root) {
        try {
            return Journal.key(root);
        } catch (PackageException e) {
            return root.getAbsolutePath();
        }
    }
}

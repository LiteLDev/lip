package org.levimc.lip.engine;

import org.codehaus.mojo.animal_sniffer.IgnoreJRERequirement;

import java.util.List;

/** Ending the programs that an operation runs (lip-workspace(7), "Running programs"). */
final class Processes {
    /** Whether the runtime has {@code java.lang.ProcessHandle} (a JVM; Android has none). */
    private static final boolean HANDLES = hasHandles();

    private Processes() {
    }

    private static boolean hasHandles() {
        try {
            Class.forName("java.lang.ProcessHandle");
            return true;
        } catch (ClassNotFoundException | LinkageError e) {
            return false;
        }
    }

    /**
     * Kills {@code p} and, where the runtime can tell them, its descendants: each process is killed right after its
     * children are listed, from the top down, so that none of them starts a process that is not killed.
     */
    static void kill(Process p) {
        if (HANDLES) {
            Tree.kill(p);
        } else {
            p.destroyForcibly();
        }
    }

    /** Loaded only where {@code ProcessHandle} exists. */
    @IgnoreJRERequirement
    private static final class Tree {
        static void kill(Process p) {
            try {
                kill(p.toHandle());
            } catch (UnsupportedOperationException | SecurityException e) {
                // the runtime cannot list the descendants
            }
            p.destroyForcibly();
        }

        private static void kill(ProcessHandle h) {
            List<ProcessHandle> children = h.children().toList();
            h.destroyForcibly();
            for (ProcessHandle c : children) kill(c);
        }
    }
}

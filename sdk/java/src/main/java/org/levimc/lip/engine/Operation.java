package org.levimc.lip.engine;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Reporter;

import java.io.File;

/**
 * One call of an operation: its memo, its reporter and the order of its phases. A concurrent operation prepares
 * without the lock, waits for it and then runs whole (lip-sdk(3), "Concurrent operations").
 */
final class Operation {
    interface Phase<T, E extends LipException> {
        T run(Http http, Reporter listener, Journal journal, boolean preparing) throws E;
    }

    private Operation() {
    }

    static <T, E extends LipException> T run(Engine engine, Cancel cancel, Reporter reporter, boolean dryRun,
                                             boolean planOnly, boolean prepares, Phase<T, E> phase) throws E, PackageException {
        File root = engine.workspaceRoot();
        String proxy = engine.config().githubProxy();
        Memo.Reports reports = new Memo.Reports(reporter);
        Http http = new Http(engine.httpClient(), engine.config().cacheDir(),
                proxy != null ? proxy : engine.defaultGithubProxy(), cancel, reports);
        Memo memo = http.memo;
        memo.concurrent = engine.isConcurrent();
        memo.refs.putAll(engine.takePlannedTags());
        Journal journal = null;
        try {
            if (!dryRun) {
                if (engine.isConcurrent() && prepares && (!Journal.exists(root) || Journal.heldHere(root))) {
                    memo.preparing = true;
                    reports.quiet(true);
                    boolean failed = true;
                    try {
                        phase.run(http, reports, null, true);
                        failed = false;
                    } catch (LipException | RuntimeException e) {
                        // Discarded: the operation under the lock decides.
                    } finally {
                        memo.settle(failed);
                        reports.endBars();
                        reports.quiet(false);
                    }
                    PackageException.checkCancel(cancel);
                }
                journal = engine.lock(cancel);
            }
            T result = phase.run(http, reports, journal, false);
            if (planOnly) engine.keepPlannedTags(memo.tags());
            return result;
        } finally {
            try {
                memo.close();
            } finally {
                if (journal != null) journal.close();
                reports.close();
            }
        }
    }
}

package org.levimc.lip.internal;

import org.levimc.lip.Progress;
import org.levimc.lip.Reporter;

/** Internal host defaults and helpers not exposed as public SDK API. */
public final class HostInternals {
    public static final String DEFAULT_APP_NAME = "lip";

    public static final Reporter NOOP_REPORTER = new Reporter() {
        @Override
        public void info(String message) {
        }

        @Override
        public void success(String message) {
        }

        @Override
        public void warning(String message) {
        }

        @Override
        public void error(String message) {
        }

        @Override
        public void progress(Progress record) {
        }
    };

    private HostInternals() {
    }
}

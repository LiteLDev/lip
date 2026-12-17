package org.levimc.lip.internal;

import org.levimc.lip.host.Progress;
import org.levimc.lip.host.Reporter;

/** Internal host defaults and helpers not exposed as public SDK API. */
public final class HostInternals {
    public static final String DEFAULT_APP_NAME = "lip";
    private static volatile String appName = "";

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

    public static void setAppName(String name) {
        appName = name == null ? "" : name.trim();
    }

    public static String appName() {
        String name = appName;
        return name.isEmpty() ? DEFAULT_APP_NAME : name;
    }
}

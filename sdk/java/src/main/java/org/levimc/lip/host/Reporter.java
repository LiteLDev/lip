package org.levimc.lip.host;

/** Where the SDK reports what it does (lip-sdk(3), "Host interfaces"): messages to the user and progress. */
public interface Reporter {
    /** A Reporter that drops everything. */
    Reporter NONE = new Reporter() {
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
        public void progress(Progress progress) {
        }
    };

    void info(String message);

    void success(String message);

    void warning(String message);

    void error(String message);

    void progress(Progress progress);
}

package org.levimc.lip.host;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;

/**
 * A package whose hook commands an operation asks the user to let run (lip-workspace(7), "Confirming hook commands").
 */
public final class HookConfirmation {
    private final String identity;

    /** The package identity: its id, then '#' and the variant when that is not "". */
    public String identity() {
        return identity;
    }

    private final String version;

    /** The version that the operation installs or uninstalls. */
    public String version() {
        return version;
    }

    private final boolean uninstall;

    /** Whether the operation uninstalls the package (only its uninstall hooks run), else installs it. */
    public boolean uninstall() {
        return uninstall;
    }

    private final List<String> commands;

    /** The commands that would run, each prefixed with its hook name, such as {@code pre_install: ./setup.sh}. */
    public List<String> commands() {
        return commands;
    }

    public HookConfirmation(String identity, String version, boolean uninstall, List<String> commands) {
        this.identity = identity;
        this.version = version == null ? "" : version;
        this.uninstall = uninstall;
        this.commands = Collections.unmodifiableList(new ArrayList<>(commands));
    }
}

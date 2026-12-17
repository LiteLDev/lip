package org.levimc.lip.host;

import org.levimc.lip.internal.HostInternals;

/** Bundle of host interfaces passed explicitly to SDK operations (prot/lip-sdk.3.scd, "host"). */
public final class Host {
    private final GameProvider gameProvider;
    private final CommandRunner commandRunner;
    private final Reporter reporter;
    private final Confirmer confirmer;
    private final Environment environment;

    public Host(GameProvider gameProvider, CommandRunner commandRunner, Reporter reporter,
            Confirmer confirmer, Environment environment) {
        if (environment == null) throw new NullPointerException("environment");
        this.gameProvider = gameProvider;
        this.commandRunner = commandRunner;
        this.reporter = reporter == null ? HostInternals.NOOP_REPORTER : reporter;
        this.confirmer = confirmer == null ? Confirmer.UNATTENDED : confirmer;
        this.environment = environment;
    }

    public GameProvider gameProvider() {
        return gameProvider;
    }

    public CommandRunner commandRunner() {
        return commandRunner;
    }

    public Reporter reporter() {
        return reporter;
    }

    public Confirmer confirmer() {
        return confirmer;
    }

    public Environment environment() {
        return environment;
    }
}

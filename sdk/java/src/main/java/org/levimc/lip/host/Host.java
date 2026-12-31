package org.levimc.lip.host;

import org.levimc.lip.internal.HostInternals;

/** Bundle of host interfaces passed explicitly to SDK operations (protocol/lip-sdk.3.scd, "host"). */
public final class Host {
    private final GameProvider gameProvider;
    private final CommandRunner commandRunner;
    private final Reporter reporter;
    private final Confirmer confirmer;
    private final AssetHandler assetHandler;
    private final SourceProvider sourceProvider;
    private final ConfigProvider configProvider;
    private final Environment environment;

    public Host(GameProvider gameProvider, CommandRunner commandRunner, Reporter reporter,
            Confirmer confirmer, Environment environment) {
        this(gameProvider, commandRunner, reporter, confirmer, null, null, environment);
    }

    public Host(GameProvider gameProvider, CommandRunner commandRunner, Reporter reporter,
            Confirmer confirmer, AssetHandler assetHandler, SourceProvider sourceProvider,
            Environment environment) {
        this(gameProvider, commandRunner, reporter, confirmer, assetHandler, sourceProvider, null, environment);
    }

    public Host(GameProvider gameProvider, CommandRunner commandRunner, Reporter reporter,
            Confirmer confirmer, AssetHandler assetHandler, SourceProvider sourceProvider,
            ConfigProvider configProvider, Environment environment) {
        if (environment == null) throw new NullPointerException("environment");
        this.gameProvider = gameProvider;
        this.commandRunner = commandRunner;
        this.reporter = reporter == null ? HostInternals.NOOP_REPORTER : reporter;
        this.confirmer = confirmer == null ? Confirmer.UNATTENDED : confirmer;
        this.assetHandler = assetHandler;
        this.sourceProvider = sourceProvider;
        this.configProvider = configProvider;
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

    public AssetHandler assetHandler() {
        return assetHandler;
    }

    public SourceProvider sourceProvider() {
        return sourceProvider;
    }

    /** Null when the host stores no configuration. */
    public ConfigProvider configProvider() {
        return configProvider;
    }

    public Environment environment() {
        return environment;
    }
}

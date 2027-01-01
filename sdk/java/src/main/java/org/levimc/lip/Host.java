package org.levimc.lip;

/**
 * What a host gives to a {@link Lip} (protocol/lip-sdk.3.scd, "Host"); the configuration and every interface may be
 * null. {@link Lip#Lip} checks it.
 */
public final class Host {
    private final Environment environment;
    private final Profile profile;
    private final Config config;
    private final GameProvider gameProvider;
    private final CommandRunner commandRunner;
    private final Reporter reporter;
    private final Confirmer confirmer;
    private final AssetHandler assetHandler;
    private final SourceProvider sourceProvider;

    public Host(Environment environment, Profile profile) {
        this(environment, profile, null, null, null, null, null, null, null);
    }

    public Host(Environment environment, Profile profile, Config config, GameProvider gameProvider,
            CommandRunner commandRunner, Reporter reporter, Confirmer confirmer, AssetHandler assetHandler,
            SourceProvider sourceProvider) {
        this.environment = environment;
        this.profile = profile;
        this.config = config;
        this.gameProvider = gameProvider;
        this.commandRunner = commandRunner;
        this.reporter = reporter;
        this.confirmer = confirmer;
        this.assetHandler = assetHandler;
        this.sourceProvider = sourceProvider;
    }

    public Environment environment() { return environment; }

    public Profile profile() { return profile; }

    /** Null for the defaults. */
    public Config config() { return config; }

    public GameProvider gameProvider() { return gameProvider; }

    /** Null when the host runs no commands. */
    public CommandRunner commandRunner() { return commandRunner; }

    /** Null when the host shows no messages. */
    public Reporter reporter() { return reporter; }

    /** Null for {@link Confirmer#UNATTENDED}. */
    public Confirmer confirmer() { return confirmer; }

    public AssetHandler assetHandler() { return assetHandler; }

    public SourceProvider sourceProvider() { return sourceProvider; }
}

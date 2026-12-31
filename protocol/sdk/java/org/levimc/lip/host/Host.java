// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.host;

/** Bundle of host interfaces passed explicitly to SDK operations. */
public final class Host {
    public Host(GameProvider gameProvider, CommandRunner commandRunner, Reporter reporter,
            Confirmer confirmer, Environment environment) { throw new UnsupportedOperationException(); }

    public Host(GameProvider gameProvider, CommandRunner commandRunner, Reporter reporter,
            Confirmer confirmer, AssetHandler assetHandler, SourceProvider sourceProvider,
            Environment environment) { throw new UnsupportedOperationException(); }

    public Host(GameProvider gameProvider, CommandRunner commandRunner, Reporter reporter,
            Confirmer confirmer, AssetHandler assetHandler, SourceProvider sourceProvider,
            ConfigProvider configProvider, Environment environment) { throw new UnsupportedOperationException(); }

    public GameProvider gameProvider() { throw new UnsupportedOperationException(); }

    public CommandRunner commandRunner() { throw new UnsupportedOperationException(); }

    public Reporter reporter() { throw new UnsupportedOperationException(); }

    public Confirmer confirmer() { throw new UnsupportedOperationException(); }

    public AssetHandler assetHandler() { throw new UnsupportedOperationException(); }

    public SourceProvider sourceProvider() { throw new UnsupportedOperationException(); }

    /** Null when the host stores no configuration. */
    public ConfigProvider configProvider() { throw new UnsupportedOperationException(); }

    public Environment environment() { throw new UnsupportedOperationException(); }
}

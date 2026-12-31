// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.engine;

import java.io.Closeable;
import java.io.File;
import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.versions.GameVersion;

/** Workspace operations of either side on one workspace. */
public final class Engine implements Closeable {
    private Engine() { throw new UnsupportedOperationException(); }

    @Override
    public void close() { throw new UnsupportedOperationException(); }

    public List<PlannedPackage> plan(List<String> requests, boolean update, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void install(List<String> requests, OperationOptions options, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void update(List<String> requests, OperationOptions options, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void uninstall(List<String> requests, OperationOptions options, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /** Plans a workspace setup without modifying the workspace and without calling {@code Confirmer}. */
    public SetupPlan planSetup(SetupRequest request, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /**
     * Carries out a workspace setup. Host confirms {@link SetupPlan#leftOut()} from {@link #planSetup} before calling;
     * {@code Confirmer.confirmGame} is called before installing or changing the game.
     */
    public void setup(SetupRequest request, OperationOptions options, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public InstalledList list(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public List<InstalledPackage> packages(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public GameVersion game(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public boolean hasJournal(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void recover(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public List<String> adopt(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public LocalPackage readLocal(File path, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public File store(LocalPackage pkg, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public boolean releaseLocalOwner(String pathPrefix, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void cacheClean(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public long cacheSize(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }
}

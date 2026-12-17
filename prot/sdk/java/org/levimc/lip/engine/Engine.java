// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.engine;

import java.io.Closeable;
import java.io.File;
import java.util.List;
import java.util.function.Predicate;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.versions.GameVersion;

/** Workspace operations of either side on one workspace (prot/lip-sdk.3.scd, "engine"; prot/lip-workspace.7.scd). */
public final class Engine implements Closeable {
    private Engine() { throw new UnsupportedOperationException(); }

    @Override
    public void close() { throw new UnsupportedOperationException(); }

    public List<PlannedPackage> plan(List<String> requests, boolean update, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void install(List<String> requests, OperationOptions options, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void update(List<String> requests, OperationOptions options, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void uninstall(List<String> requests, OperationOptions options, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /**
     * Plans a single-transaction atomic workspace setup without modifying the workspace and without calling
     * {@code Confirmer} (prot/lip-setup.1.scd; prot/lip-sdk.3.scd, "Workspace setup").
     */
    public SetupPlan planSetup(SetupRequest request, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /**
     * Carries out a single-transaction atomic workspace setup (prot/lip-setup.1.scd; prot/lip-sdk.3.scd, "Workspace
     * setup"). Host confirms {@link SetupPlan#leftOut()} from {@link #planSetup} before calling;
     * {@code Confirmer.confirmGame} is called before installing or changing the game.
     */
    public void setup(SetupRequest request, OperationOptions options, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public InstalledList list(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public List<InstalledPackage> packages(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public GameVersion game(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public boolean hasJournal(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void recover(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public List<String> adopt(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public File store(LocalPackage pkg, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public String importLocalMod(File path, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void releaseLocalMod(String identity, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public boolean importModFolder(String folder, File directory, Predicate<String> replace, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public boolean releaseModFolder(String folder, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void cacheClean(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public long cacheSize(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }
}

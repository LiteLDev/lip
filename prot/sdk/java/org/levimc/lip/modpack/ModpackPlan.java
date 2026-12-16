// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.modpack;

import java.io.File;
import java.util.Collection;
import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.versions.GameVersion;

/**
 * What exporting a workspace shares (prot/lip-sdk.3.scd, "modpack": {@code ModpackPlan { items, game, loader }}), from
 * {@link Modpack#plan}. The selection of an export is the set of the ids of the items and dependencies left out.
 */
public final class ModpackPlan {
    private ModpackPlan() { throw new UnsupportedOperationException(); }

    String leviLamina;

    /** What it can embed. */
    public List<ModpackItem> items() { throw new UnsupportedOperationException(); }

    /**
     * The game of the workspace. Its release a.b.c is the range of the game dependency, and its build hint the
     * variant: "" for a client instance, whose entry has the side "client", and "windows" or "linux" for a server
     * workspace, whose entry has the side "server".
     */
    public GameVersion game() { throw new UnsupportedOperationException(); }

    /** The exact range of LeviLamina when the workspace has it, else null (a modpack without a loader). */
    public String loader() { throw new UnsupportedOperationException(); }

    /** The packages that it depends on instead of embedding them, LeviLamina first. */
    public List<ModpackDependency> dependencies() { throw new UnsupportedOperationException(); }

    /** The items an export with the ids {@code excluded} left out writes (null: none): configuration goes with its owner. */
    public List<ModpackItem> chosen(Collection<String> excluded) { throw new UnsupportedOperationException(); }

    /** The dependencies an export with the ids {@code excluded} left out depends on (null: none): required ones always. */
    public List<ModpackDependency> chosenDependencies(Collection<String> excluded) { throw new UnsupportedOperationException(); }

    /** The bytes the chosen items put into the archive. */
    public long size(Collection<String> excluded) { throw new UnsupportedOperationException(); }

    /**
     * The package file of the modpack ({@code lip.toml}) for the platform {@code platform}, with the ids
     * {@code excluded} left out. Its game dependency is {@code github.com/LiteLDev/minecraft}, with the build hint of
     * the game as its variant when that is not "" (prot/lip-package.7.scd, "Dependency kinds"). Fails with
     * {@code ERR_PKG_INVALID_ARGUMENT} when the meta makes no valid package file or the meta or the platform is null.
     */
    public byte[] manifest(List<String> excluded, ModpackMeta meta, String platform) throws LipException { throw new UnsupportedOperationException(); }

    /**
     * Writes the archive of the modpack of the files of {@code workspace}, the workspace of the plan, to
     * {@code output}, for the platform of the state file of the workspace, with the ids {@code excluded} left out; the
     * archive and the compressed packs and worlds are written in the directory of {@code output} first, and the
     * archive then replaces {@code output}. {@code output} is left as it was when it fails: with
     * {@code ERR_PKG_TASK_CANCELLED} when {@code cancel} fires, {@code ERR_PKG_INVALID_ARGUMENT} when
     * {@code workspace} is not the workspace of the plan or the meta makes no valid package file, and
     * {@code ERR_PKG_OPERATION_FAILED} when a file cannot be read or written.
     */
    public void write(File workspace, List<String> excluded, ModpackMeta meta, File output, Cancel cancel)
            throws LipException { throw new UnsupportedOperationException(); }
}

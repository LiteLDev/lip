package org.levimc.lip.modpack;

import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InterruptedIOException;
import java.io.OutputStream;
import java.nio.file.Files;
import java.nio.file.StandardCopyOption;
import java.util.ArrayList;
import java.util.Collection;
import java.util.Collections;
import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.versions.GameVersion;

/**
 * What exporting a workspace shares (lip-sdk(3), "modpack": {@code ModpackPlan { items, game, loader }}), from
 * {@link Modpack#plan}. The selection of an export is the set of the ids of the items and dependencies left out.
 */
public final class ModpackPlan {
    private final List<ModpackDependency> dependencies = new ArrayList<>();
    private final List<ModpackItem> items = new ArrayList<>();
    private final GameVersion game;
    String leviLamina;
    final File root;
    final String platform;

    ModpackPlan(File root, String platform, GameVersion game) {
        this.root = root;
        this.platform = platform;
        this.game = game;
    }

    /** What it can embed. */
    public List<ModpackItem> items() {
        return items;
    }

    /**
     * The game of the workspace. Its release a.b.c is the range of the game dependency, and its build hint the
     * variant: "" for a client instance, whose entry has the side "client", and "windows" or "linux" for a server
     * workspace, whose entry has the side "server".
     */
    public GameVersion game() {
        return game;
    }

    /** The exact range of LeviLamina when the workspace has it, else null (a modpack without a loader). */
    public String loader() {
        return leviLamina;
    }

    /** The packages that it depends on instead of embedding them, LeviLamina first. */
    public List<ModpackDependency> dependencies() {
        return dependencies;
    }

    /** The items an export with the ids {@code excluded} left out writes (null: none): configuration goes with its owner. */
    public List<ModpackItem> chosen(Collection<String> excluded) {
        if (excluded == null) excluded = Collections.emptyList();
        List<ModpackItem> out = new ArrayList<>();
        for (ModpackItem it : items) {
            if (!excluded.contains(it.id()) && (it.owner() == null || !excluded.contains(it.owner())
                    || isRequired(it.owner()))) {
                out.add(it);
            }
        }
        return out;
    }

    /** The dependencies an export with the ids {@code excluded} left out depends on (null: none): required ones always. */
    public List<ModpackDependency> chosenDependencies(Collection<String> excluded) {
        if (excluded == null) excluded = Collections.emptyList();
        List<ModpackDependency> out = new ArrayList<>();
        for (ModpackDependency d : dependencies) if (d.required() || !excluded.contains(d.id())) out.add(d);
        return out;
    }

    private boolean isRequired(String id) {
        for (ModpackDependency d : dependencies) if (d.required() && d.id().equals(id)) return true;
        return false;
    }

    /** The bytes the chosen items put into the archive. */
    public long size(Collection<String> excluded) {
        long n = 0;
        for (ModpackItem it : chosen(excluded)) n += it.size();
        return n;
    }

    /**
     * The package file of the modpack ({@code lip.toml}) for the platform {@code platform}, with the ids
     * {@code excluded} left out. Its game dependency is {@code github.com/LiteLDev/minecraft}, with the build hint of
     * the game as its variant when that is not "" (lip-package(7), "Dependency kinds"). Fails with
     * {@code ERR_PKG_INVALID_ARGUMENT} when the meta makes no valid package file or the meta or the platform is null.
     */
    public byte[] manifest(List<String> excluded, ModpackMeta meta, String platform) throws LipException {
        if (meta == null || platform == null) {
            throw new LipException(Modpack.ERR_INVALID_ARGUMENT, "a modpack needs its meta and its platform");
        }
        try {
            return ModpackExport.manifest(this, orNone(excluded), meta, platform);
        } catch (IllegalArgumentException e) {
            throw new LipException(Modpack.ERR_INVALID_ARGUMENT, e.getMessage(), e);
        }
    }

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
            throws LipException {
        if (workspace == null || meta == null || output == null) {
            throw new LipException(Modpack.ERR_INVALID_ARGUMENT, "a modpack needs its workspace, meta and output");
        }
        if (!same(workspace, root)) {
            throw new LipException(Modpack.ERR_INVALID_ARGUMENT, "the workspace is not the one of the plan: " + workspace);
        }
        File tmpDir = output.getAbsoluteFile().getParentFile();
        File tmp = null;
        try {
            tmp = File.createTempFile(".modpack-", ".tmp", tmpDir);
            try (OutputStream out = new FileOutputStream(tmp)) {
                ModpackExport.write(this, root, orNone(excluded), meta, out, tmpDir, null, cancel);
            }
            Files.move(tmp.toPath(), output.toPath(), StandardCopyOption.REPLACE_EXISTING);
            tmp = null;
        } catch (IllegalArgumentException e) {
            throw new LipException(Modpack.ERR_INVALID_ARGUMENT, e.getMessage(), e);
        } catch (InterruptedIOException e) {
            throw new LipException(Modpack.ERR_CANCELLED, "the export was cancelled", e);
        } catch (IOException e) {
            if (cancel != null && cancel.isCancelled()) {
                throw new LipException(Modpack.ERR_CANCELLED, "the export was cancelled", e);
            }
            throw new LipException(Modpack.ERR_OPERATION_FAILED, e.getMessage(), e);
        } finally {
            if (tmp != null) tmp.delete();
        }
    }

    private static List<String> orNone(List<String> excluded) {
        return excluded == null ? Collections.<String>emptyList() : excluded;
    }

    private static boolean same(File a, File b) {
        try {
            return a.getCanonicalFile().equals(b.getCanonicalFile());
        } catch (IOException e) {
            return a.getAbsoluteFile().equals(b.getAbsoluteFile());
        }
    }
}

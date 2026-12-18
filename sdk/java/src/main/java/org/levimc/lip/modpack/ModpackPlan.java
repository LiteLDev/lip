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
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Progress;
import org.levimc.lip.host.ProgressStage;
import org.levimc.lip.host.ProgressUnit;
import org.levimc.lip.host.Reporter;
import org.levimc.lip.versions.GameVersion;

/** Export plan returned by {@link Modpack#plan} (prot/lip-sdk.3.scd, "modpack"). */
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

    public List<ModpackItem> items() {
        return items;
    }

    public GameVersion game() {
        return game;
    }

    public String loader() {
        return leviLamina;
    }

    List<ModpackDependency> dependencies() {
        return dependencies;
    }

    List<ModpackItem> chosen(Collection<String> excluded) {
        if (excluded == null) excluded = Collections.emptyList();
        List<ModpackItem> out = new ArrayList<>();
        for (ModpackItem it : items) {
            if (it.kind() == Kind.DEPENDENCY) continue;
            if (!excluded.contains(it.id()) && (it.owner() == null || !excluded.contains(it.owner())
                    || isRequired(it.owner()))) {
                out.add(it);
            }
        }
        return out;
    }

    List<ModpackDependency> chosenDependencies(Collection<String> excluded) {
        if (excluded == null) excluded = Collections.emptyList();
        List<ModpackDependency> out = new ArrayList<>();
        for (ModpackDependency d : dependencies) if (d.required() || !excluded.contains(d.id())) out.add(d);
        return out;
    }

    private boolean isRequired(String id) {
        for (ModpackDependency d : dependencies) if (d.required() && d.id().equals(id)) return true;
        return false;
    }

    long size(Collection<String> excluded) {
        long n = 0;
        for (ModpackItem it : chosen(excluded)) n += it.size();
        return n;
    }

    public byte[] manifest(List<String> excluded, ModpackMeta meta, String platform) throws LipException {
        if (meta == null || platform == null) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, "a modpack needs its meta and its platform");
        }
        try {
            return ModpackExport.manifest(this, orNone(excluded), meta, platform);
        } catch (IllegalArgumentException e) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, e.getMessage(), e);
        }
    }

    public void write(File workspace, List<String> excluded, ModpackMeta meta, File output, Cancel cancel)
            throws LipException {
        write(workspace, excluded, meta, output, null, cancel);
    }

    public void write(File workspace, List<String> excluded, ModpackMeta meta, File output, Reporter reporter, Cancel cancel)
            throws LipException {
        if (workspace == null || meta == null || output == null) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, "a modpack needs its workspace, meta and output");
        }
        if (!same(workspace, root)) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, "the workspace is not the one of the plan: " + workspace);
        }
        File tmpDir = output.getAbsoluteFile().getParentFile();
        File tmp = null;
        long[] last = new long[] {0, 0};
        ModpackExport.Progress prog = reporter == null ? null : (done, total) -> {
            last[0] = done;
            last[1] = total;
            reporter.progress(new Progress("modpack_export", ProgressStage.TASK, null, ProgressUnit.BYTES, done, total, false));
        };
        try {
            tmp = File.createTempFile(".modpack-", ".tmp", tmpDir);
            try (OutputStream out = new FileOutputStream(tmp)) {
                ModpackExport.write(this, root, orNone(excluded), meta, out, tmpDir, prog, cancel);
            }
            Files.move(tmp.toPath(), output.toPath(), StandardCopyOption.REPLACE_EXISTING);
            tmp = null;
        } catch (IllegalArgumentException e) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, e.getMessage(), e);
        } catch (InterruptedIOException e) {
            throw new LipException(ErrorCodes.ERR_PKG_TASK_CANCELLED, "the export was cancelled", e);
        } catch (IOException e) {
            if (cancel != null && cancel.isCancelled()) {
                throw new LipException(ErrorCodes.ERR_PKG_TASK_CANCELLED, "the export was cancelled", e);
            }
            throw new LipException(ErrorCodes.ERR_PKG_OPERATION_FAILED, e.getMessage(), e);
        } finally {
            if (reporter != null) {
                reporter.progress(new Progress("modpack_export", ProgressStage.TASK, null, ProgressUnit.BYTES, last[0], last[1], true));
            }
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

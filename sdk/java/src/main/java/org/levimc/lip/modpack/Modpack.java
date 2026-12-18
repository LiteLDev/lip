package org.levimc.lip.modpack;

import java.io.File;
import java.util.Locale;

import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.packagefile.StateFile;
import org.levimc.lip.versions.GameVersion;

/** Operations of the module {@code modpack} (prot/lip-sdk.3.scd, "modpack"; prot/lip-pkg.1.scd, "lip pkg export"). */
public final class Modpack {
    static final String EXTENSION = ".mcmodpack";

    private Modpack() {
    }

    public static ModpackPlan plan(File workspace, StateFile state, GameVersion game, Cancel cancel) throws LipException {
        return plan(workspace, state, game, (PlanOptions) null, cancel);
    }

    public static ModpackPlan plan(File workspace, StateFile state, GameVersion game, PlanOptions options, Cancel cancel)
            throws LipException {
        if (cancel != null && cancel.isCancelled()) {
            throw new LipException(ErrorCodes.ERR_PKG_TASK_CANCELLED, "the export was cancelled");
        }
        if (state == null) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, "the workspace has no state file");
        }
        File gameData = game != null && !game.buildHint().isEmpty() ? workspace : null;
        try {
            return ModpackExport.plan(workspace, ModpackExport.Pkg.of(state), state.platform(), gameData, options, game);
        } catch (IllegalArgumentException e) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, e.getMessage(), e);
        }
    }

    static ModpackPlan plan(File workspace, StateFile state, GameVersion game, File gameData, Cancel cancel)
            throws LipException {
        if (cancel != null && cancel.isCancelled()) {
            throw new LipException(ErrorCodes.ERR_PKG_TASK_CANCELLED, "the export was cancelled");
        }
        if (state == null) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, "the workspace has no state file");
        }
        try {
            return ModpackExport.plan(workspace, ModpackExport.Pkg.of(state), state.platform(), gameData, null, game);
        } catch (IllegalArgumentException e) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, e.getMessage(), e);
        }
    }

    static boolean isModpackFile(String fileName) {
        return fileName != null && fileName.toLowerCase(Locale.ROOT).endsWith(EXTENSION);
    }

    static String fileName(ModpackMeta meta) {
        String name = meta.name().isEmpty() ? slug(meta.id()) : meta.name();
        return safe(name) + "-" + safe(meta.version()) + EXTENSION;
    }

    private static String safe(String part) {
        return part.replaceAll("[\\\\/:*?\"<>|\\p{Cntrl}]", "_");
    }

    static String slug(String name) {
        String s = (name == null ? "" : name).toLowerCase(Locale.ROOT).replaceAll("[^a-z0-9]+", "-")
                .replaceAll("^-+|-+$", "");
        return s.isEmpty() ? "modpack" : s;
    }
}

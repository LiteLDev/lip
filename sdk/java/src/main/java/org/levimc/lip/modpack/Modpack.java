package org.levimc.lip.modpack;

import java.io.File;
import java.util.Locale;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.engine.PackageEngine;
import org.levimc.lip.versions.GameVersion;

/** The operations of the module modpack (lip-sdk(3), "modpack"; lip-pkg(1), "lip pkg export"). */
public final class Modpack {
    /** The file extension of a modpack, shared by lip and the launchers. */
    public static final String EXTENSION = ".mcmodpack";

    static final String ERR_CANCELLED = "ERR_PKG_TASK_CANCELLED";
    static final String ERR_INVALID_ARGUMENT = "ERR_PKG_INVALID_ARGUMENT";
    static final String ERR_OPERATION_FAILED = "ERR_PKG_OPERATION_FAILED";

    private Modpack() {
    }

    /**
     * The content of {@code workspace} and what it needs, given its state file {@code state}, whose platform is that of
     * the archive that {@link ModpackPlan#write} writes, and its game {@code game}. A server workspace (the build hint "windows" or "linux") shares its packs and its worlds
     * ({@code worlds/}); a client instance, whose game data the host keeps where it likes, shares none: a launcher
     * names its game data with {@link #plan(File, PackageEngine.State, GameVersion, File, Cancel)}.
     */
    public static ModpackPlan plan(File workspace, PackageEngine.State state, GameVersion game, Cancel cancel)
            throws LipException {
        File gameData = game != null && !game.buildHint().isEmpty() ? workspace : null;
        return plan(workspace, state, game, gameData, cancel);
    }

    /**
     * {@link #plan(File, PackageEngine.State, GameVersion, Cancel)} with the game data {@code gameData}: for a client
     * instance its {@code games/com.mojang} (worlds in {@code minecraftWorlds/}), for a server workspace the workspace
     * itself (worlds in {@code worlds/}); null shares no packs and worlds. Fails with {@code ERR_PKG_INVALID_ARGUMENT}
     * when {@code state} or {@code game} is null or the build hint of the game is not "", "windows" or "linux", and with
     * {@code ERR_PKG_TASK_CANCELLED} when {@code cancel} fired.
     */
    public static ModpackPlan plan(File workspace, PackageEngine.State state, GameVersion game, File gameData,
            Cancel cancel) throws LipException {
        if (cancel != null && cancel.isCancelled()) throw new LipException(ERR_CANCELLED, "the export was cancelled");
        if (state == null) throw new LipException(ERR_INVALID_ARGUMENT, "the workspace has no state file");
        try {
            return ModpackExport.plan(workspace, ModpackExport.Pkg.of(state.packages), state.platform, gameData, game);
        } catch (IllegalArgumentException e) {
            throw new LipException(ERR_INVALID_ARGUMENT, e.getMessage(), e);
        }
    }

    /** Whether a file name has the modpack extension ({@link #EXTENSION}), in any case. */
    public static boolean isModpackFile(String fileName) {
        return fileName != null && fileName.toLowerCase(Locale.ROOT).endsWith(EXTENSION);
    }

    /**
     * The file name of an export: "&lt;name&gt;-&lt;version&gt;.mcmodpack", the name being the slug of the id when
     * empty; characters that a file name cannot hold become '_'.
     */
    public static String fileName(ModpackMeta meta) {
        String name = meta.name().isEmpty() ? slug(meta.id()) : meta.name();
        return safe(name) + "-" + safe(meta.version()) + EXTENSION;
    }

    private static String safe(String part) {
        return part.replaceAll("[\\\\/:*?\"<>|\\p{Cntrl}]", "_");
    }

    /** A path segment of a module path for a name: lowercase ASCII letters, digits and '-', or "modpack". */
    public static String slug(String name) {
        String s = (name == null ? "" : name).toLowerCase(Locale.ROOT).replaceAll("[^a-z0-9]+", "-")
                .replaceAll("^-+|-+$", "");
        return s.isEmpty() ? "modpack" : s;
    }
}

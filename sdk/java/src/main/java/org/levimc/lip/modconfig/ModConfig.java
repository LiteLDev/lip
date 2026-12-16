package org.levimc.lip.modconfig;

import java.io.File;
import java.util.List;

import com.google.gson.JsonElement;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/**
 * The operations of the module modconfig (lip-sdk(3), "modconfig"): the configuration files of mods (lip-tui(1),
 * "Configuration", "Schemas"). A failure has one of the codes {@code ERR_MODCFG_*} ({@link ConfigException}), or
 * {@code ERR_PKG_TASK_CANCELLED} when {@code cancel} fired.
 */
public final class ModConfig {
    private ModConfig() {
    }

    /** The configuration files of the mod directory {@code modDirectory}, as relative paths. */
    public static List<String> files(File modDirectory) {
        return ConfigFiles.list(modDirectory);
    }

    /** Reads the configuration file {@code file} (a relative path) of the mod of {@code source}, with its schema. */
    public static ReadResult read(SchemaSource source, String file, Cancel cancel) throws LipException {
        checkCancel(cancel);
        return new ModConfigService(source).read(file);
    }

    /**
     * Checks the change of the value at {@code location} (a JSON Pointer) of {@code file} from {@code before} to
     * {@code after} against the schema that the file names now: the change is not taken when it gives an error at the
     * location or below it that {@code before} does not give.
     */
    public static CheckResult check(SchemaSource source, String file, JsonElement before, JsonElement after,
            String location, Cancel cancel) throws LipException {
        checkCancel(cancel);
        ModConfigService service = new ModConfigService(source);
        service.read(file);
        return service.check(file, before, after, location);
    }

    /** Writes {@code value} to {@code file}, keeping its format and, for TOML, its comments. */
    public static void save(SchemaSource source, String file, JsonElement value, Cancel cancel) throws LipException {
        checkCancel(cancel);
        new ModConfigService(source).save(file, value);
    }

    private static void checkCancel(Cancel cancel) throws LipException {
        if (cancel != null && cancel.isCancelled()) {
            throw new LipException("ERR_PKG_TASK_CANCELLED", "the operation was cancelled");
        }
    }
}

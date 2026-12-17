package org.levimc.lip.modconfig;

import java.io.File;
import java.util.List;

import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;

/** Operations of the module {@code modconfig} (prot/lip-sdk.3.scd, "modconfig"; prot/lip-tui.1.scd). */
public final class ModConfig {
    private ModConfig() {
    }

    public static List<String> files(File modDirectory) {
        return ConfigFiles.list(modDirectory);
    }

    public static ReadResult read(SchemaSource source, String file, Cancel cancel) throws LipException {
        checkCancel(cancel);
        return new ModConfigService(source).read(file);
    }

    public static CheckResult check(SchemaSource source, String file, Node before, Node after,
            String location, Cancel cancel) throws LipException {
        checkCancel(cancel);
        ModConfigService service = new ModConfigService(source);
        service.read(file);
        return service.check(file, before, after, location);
    }

    public static void save(SchemaSource source, String file, Node value, Cancel cancel) throws LipException {
        checkCancel(cancel);
        new ModConfigService(source).save(file, value);
    }

    public static ConfigEditor edit(SchemaSource source, String file, ReadResult read) {
        return new ConfigEditor(new ModConfigService(source), file, read);
    }

    private static void checkCancel(Cancel cancel) throws LipException {
        if (cancel != null && cancel.isCancelled()) {
            throw new LipException(ErrorCodes.ERR_PKG_TASK_CANCELLED, "the operation was cancelled");
        }
    }
}

package org.levimc.lip.host;

import java.io.File;
import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.TreeMap;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;

/** A host that stores its configuration in memory. */
public final class MemoryConfig implements ConfigProvider {
    public final Map<String, String> user = new TreeMap<>();
    public final Map<String, String> workspace = new TreeMap<>();
    /** Each call, as its name, its workspace, its key and its value, those that it has. */
    public final List<String> calls = new ArrayList<>();
    /** What every call fails with, when not null. */
    public LipException failure;

    @Override
    public String get(File workspace, String key, Cancel cancel) throws LipException {
        return of(workspace, "get", key).get(key);
    }

    @Override
    public Map<String, String> list(File workspace, Cancel cancel) throws LipException {
        return of(workspace, "list");
    }

    @Override
    public void set(File workspace, String key, String value, Cancel cancel) throws LipException {
        of(workspace, "set", key, value).put(key, value);
    }

    @Override
    public void delete(File workspace, String key, Cancel cancel) throws LipException {
        of(workspace, "delete", key).remove(key);
    }

    private Map<String, String> of(File workspace, String call, String... rest) throws LipException {
        calls.add(call + " " + (workspace == null ? "user" : workspace) + (rest.length == 0 ? "" : " " + String.join(" ", rest)));
        if (failure != null) throw failure;
        return workspace == null ? user : this.workspace;
    }
}

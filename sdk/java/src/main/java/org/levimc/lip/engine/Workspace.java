package org.levimc.lip.engine;

import org.levimc.lip.Cancel;
import org.levimc.lip.host.CommandRunner;
import org.levimc.lip.host.ProgressStage;
import org.levimc.lip.host.ProgressUnit;
import org.levimc.lip.host.Reporter;
import org.levimc.lip.internal.BedrockHelper;
import org.levimc.lip.internal.HostInternals;

import com.google.gson.GsonBuilder;
import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import java.io.BufferedReader;
import java.io.ByteArrayInputStream;
import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.LinkOption;
import java.nio.file.StandardCopyOption;
import java.nio.file.attribute.PosixFilePermission;
import java.nio.file.attribute.PosixFilePermissions;
import java.security.DigestInputStream;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;

/**
 * The steps of installing and uninstalling packages (workspace 2, 4). It runs twice per operation: first
 * as a plan on a simulated workspace (no journal, no hooks), which makes every early failure (workspace 6
 * rule 1) happen before any change, each step checked against the workspace as the steps before it leave
 * it; then on disk, each change through the {@link Journal}. Ownership is tracked across the steps.
 */
final class Workspace {
    static final String MODS = "mods";
    private static final int NONE = 0, FILE = 1, DIR = 2;

    private final File root, cacheDir;
    /** Null while planning. */
    private final Journal journal;
    private final boolean runHooks;
    /** Runs the hook commands; null when the host runs none. */
    private CommandRunner runner;
    /** Package keys whose install or uninstall hooks do not run (the user did not confirm them). */
    private final Set<String> skipInstallHooks = new HashSet<>(), skipUninstallHooks = new HashSet<>();
    private final Cancel cancel;
    private final Reporter listener;
    /**
     * Owned path to the identities of the packages that own it, in installation order: the last is its active owner
     * (a package that overrode the file of another is above it). No path maps to an empty list.
     */
    private final Map<String, List<String>> owners = new HashMap<>();
    /** The lowercase identities of the packages whose files each package may override, by its lowercase identity. */
    private final Map<String, Set<String>> overridable = new HashMap<>();
    /** The files of other packages that each package the operation installs overrode, by its lowercase identity. */
    private final Map<String, JsonArray> overrides = new HashMap<>();
    /** Planning: what the earlier steps made of a path (it overrides the disk). */
    private final Map<String, Integer> simulated = new HashMap<>();
    private final BedrockLayout layout;
    /** The directories of the layout beside the workspace ("../..."): changes outside it stay strictly below them. */
    private final List<String> outside;
    /** The packs of each package the operation installs, in installation order: lowercase identity to packs. */
    private final Map<String, List<BedrockHelper.Pack>> installedPacks = new LinkedHashMap<>();
    /** The packs of each package the operation uninstalls: lowercase identity to {pack id, "b" or "r"}. */
    private final Map<String, List<String[]>> removedPacks = new LinkedHashMap<>();
    /** The world directories of the "mcworld" assets of the operation. */
    private final Set<String> assetWorlds = new LinkedHashSet<>();

    /** {@code cacheDir} is the cache directory, which holds the temporary files of the operation (lip-userspace(7)). */
    Workspace(File root, List<StateFile.Pkg> installed, Journal journal, boolean runHooks, Cancel cancel, Reporter listener,
              BedrockLayout layout, File cacheDir) {
        this.cacheDir = cacheDir;
        this.layout = layout;
        this.outside = Journal.outsideRoots(layout);
        this.root = root;
        this.journal = journal;
        this.runHooks = runHooks && journal != null;
        this.cancel = cancel;
        this.listener = listener;
        for (StateFile.Pkg p : installed) for (String f : p.files) addOwner(f, p.identity());
    }

    /**
     * Sets the packages whose files each package may override: by the lowercase identity of a package P, the lowercase
     * identities of the packages O that P depends on, directly or through other packages, and that do not depend on P
     * (lip-workspace(7), "Installing and uninstalling").
     */
    void overridable(Map<String, Set<String>> byPackage) {
        overridable.putAll(byPackage);
    }

    /** The {@code overrides} of a package that the operation installed (lowercase identity); null when none. */
    JsonArray overridesOf(String key) {
        JsonArray a = overrides.get(key);
        return a == null || a.size() == 0 ? null : a.deepCopy();
    }

    /** Sets what runs the hook commands (null: the host runs none). */
    void commandRunner(CommandRunner runner) {
        this.runner = runner;
    }

    /** Runs no install hooks of the packages {@code install}, and no uninstall hooks of {@code uninstall} (keys). */
    void skipHooks(Set<String> install, Set<String> uninstall) {
        skipInstallHooks.addAll(install);
        skipUninstallHooks.addAll(uninstall);
    }

    /** Creates {@code mods} when missing; a link there is a failure (workspace 2). */
    void prepareMods() throws PackageException {
        if (Files.isSymbolicLink(new File(root, MODS).toPath())) {
            throw new PackageException(PackageException.Kind.INVALID_WORKSPACE, null, "'mods' in the workspace is a link");
        }
        int k = kind(MODS);
        if (k == FILE) throw conflict("'mods' in the workspace is not a directory");
        if (k == NONE) mkdir(MODS);
    }

    /** Uninstalls an installed package (workspace 4). */
    void uninstall(StateFile.Pkg p, Manifest.Entry e) throws PackageException {
        String me = Resolver.key(p.identity());
        if (e.hasPacks() && layout.unavailable() == null) {
            List<String[]> packs = new ArrayList<>();
            for (String f : p.files) {
                String[] parts = f.split("/");
                if (parts.length < 2 || !parts[parts.length - 1].equalsIgnoreCase(BedrockHelper.MANIFEST)) continue;
                String dir = BedrockHelper.parent(f), parent = BedrockHelper.parent(dir), id = dir.substring(dir.lastIndexOf('/') + 1);
                if (parent.equalsIgnoreCase(layout.behaviorPacks())) packs.add(new String[] {id, "b"});
                if (parent.equalsIgnoreCase(layout.resourcePacks())) packs.add(new String[] {id, "r"});
            }
            removedPacks.put(me, packs);
        }
        boolean uninstallHooks = !skipUninstallHooks.contains(me);
        if (uninstallHooks) hooks(e.preUninstall, p.identity(), "pre_uninstall");
        Map<String, StateFile.Override> overridden = new HashMap<>();
        for (StateFile.Override o : p.overrides()) overridden.put(o.path, o);
        // A file that another package has overridden since is left to it; the others are released at once, so that
        // purge spares only the files of other packages.
        Set<String> mine = new HashSet<>();
        for (String f : p.files) {
            String active = ownerOf(f);
            if (active == null || Resolver.key(active).equals(me)) mine.add(f);
            releaseOwner(f, me);
        }
        int done = 0;
        for (String f : p.files) {
            PackageException.checkCancel(cancel);
            Http.progress(listener, "remove:" + p.identity(), ProgressStage.REMOVE, p.identity(), ProgressUnit.FILES, done++, p.files.size(), false);
            if (!mine.contains(f) || matchesAny(e.preserve, f)) continue;
            StateFile.Override o = overridden.get(f);
            if (o != null) restore(p.identity(), o); // the file returns to the package whose file it was
            else if (kind(f) == FILE) delete(f);
        }
        for (String glob : e.purge) {
            String[] segs = (glob.endsWith("/") ? glob.substring(0, glob.length() - 1) : glob).split("/");
            int literal = 0;
            while (literal < segs.length - 1 && !Glob.hasMeta(segs[literal])) literal++;
            String base = String.join("/", Arrays.asList(segs).subList(0, literal));
            int depth = glob.contains("**") ? Integer.MAX_VALUE : segs.length - literal;
            if (base.isEmpty() || kind(base) == DIR) purge(glob, base, depth);
        }
        Http.progress(listener, "remove:" + p.identity(), ProgressStage.REMOVE, p.identity(), ProgressUnit.FILES, p.files.size(), p.files.size(), true);
        if (uninstallHooks) hooks(e.postUninstall, p.identity(), "post_uninstall");
    }

    void removeDisabledManifests(StateFile.Pkg removed, Manifest.Entry entry) throws PackageException {
        for (String f : removed.files) {
            String[] parts = f.split("/", -1);
            if (parts.length != 3 || !parts[0].equalsIgnoreCase(MODS) || !parts[2].equals("manifest.json")) continue;
            if (matchesAny(entry.preserve, f) || kind(f) != NONE) continue;
            String disabled = f + ".close";
            boolean owned = false;
            for (String path : owners.keySet()) {
                if (path.equalsIgnoreCase(f) || path.equalsIgnoreCase(disabled)) {
                    owned = true;
                    break;
                }
            }
            if (!owned && !matchesAny(entry.preserve, disabled) && kind(disabled) == FILE) delete(disabled);
        }
    }

    /** Deletes the paths below {@code dir} that match {@code glob} exactly, {@code depth} levels down. */
    private void purge(String glob, String dir, int depth) throws PackageException {
        for (String name : list(dir)) {
            String path = dir.isEmpty() ? name : dir + "/" + name;
            boolean isDir = kind(path) == DIR;
            if (path.equals(Journal.DIR)) continue;
            boolean match = !path.equals(MODS) && (glob.endsWith("/")
                    ? isDir && Glob.matches(glob.substring(0, glob.length() - 1), path) : !isDir && Glob.matches(glob, path));
            if (match) deleteAll(path, isDir);
            else if (isDir && depth > 1) purge(glob, path, depth - 1);
        }
    }

    /** Deletes a file, or a directory with everything below it, sparing files that packages own. */
    private void deleteAll(String path, boolean isDir) throws PackageException {
        PackageException.checkCancel(cancel);
        if (!isDir) {
            if (!owners.containsKey(path)) delete(path);
            return;
        }
        for (String name : list(path)) deleteAll(path + "/" + name, kind(path + "/" + name) == DIR);
        deleteOnCommit(path);
    }

    void importLocalMod(String folder, Archive archive, java.util.function.Predicate<String> replace)
            throws PackageException {
        prepareMods();
        String prefix = MODS + "/" + folder + "/";
        String manifest = prefix + BedrockHelper.MANIFEST;
        String disabled = manifest + ".close";
        boolean wasDisabled = kind(disabled) == FILE;
        for (String path : archive.files()) {
            PackageException.checkCancel(cancel);
            String dest = prefix + path;
            boolean disabledManifest = wasDisabled && dest.equals(manifest);
            if (disabledManifest) dest = disabled;
            checkWrite(dest, null);
            if (!disabledManifest && kind(dest) == FILE && !replace.test(path)) continue;
            createParents(dest);
            write(dest, archive, path);
        }
        if (wasDisabled && kind(manifest) == FILE) delete(manifest);
    }

    private void createParents(String path) throws PackageException {
        for (int i = firstParentEnd(path); i >= 0; i = path.indexOf('/', i + 1)) {
            String parent = path.substring(0, i);
            if (kind(parent) == NONE) mkdir(parent);
        }
    }

    /** Installs a package (workspace 4); returns the files it owns, in the order written. */
    List<String> install(Resolver r, Resolver.Candidate c, boolean restoreMissing) throws PackageException {
        String me = Resolver.key(c.identity);
        Manifest.Entry e = c.entry;
        Map<String, Object[]> writes = new LinkedHashMap<>(); // destination -> {archive, path in it, owned}
        List<BedrockHelper.Pack> packs = new ArrayList<>();
        for (int ai = 0; ai < e.assets.size(); ai++) {
            Manifest.Asset a = e.assets.get(ai);
            if (a.bedrock() && layout.unavailable() != null) {
                throw new PackageException(PackageException.Kind.INVALID_WORKSPACE, c.source.toString(), "Cannot install "
                        + c.identity + ": its asset " + ai + " (" + a.describe() + ") is Bedrock content, which " + layout.unavailable() + ".");
            }
            Archive archive = r.asset(c, a);
            if (a.bedrock()) {
                bedrock(r, c, ai, a, archive, writes, packs);
                continue;
            }
            if (a.type.equals("mcmod")) {
                for (String f : archive.files()) put(writes, MODS + "/" + c.modName(a) + "/" + f, archive, f);
                continue;
            }
            List<String> files = new ArrayList<>(archive.files());
            if (a.type.equals("self")) files.remove(c.manifest.packageFile);
            for (Manifest.Place pl : a.place) {
                String prefix = pl.src;
                if (pl.form == Manifest.Place.Form.GLOB) {
                    String[] segs = pl.src.split("/");
                    StringBuilder b = new StringBuilder();
                    for (int i = 0; i < segs.length - 1 && !Glob.hasMeta(segs[i]); i++) b.append(segs[i]).append('/');
                    prefix = b.toString();
                }
                int n = 0;
                for (String f : files) {
                    boolean hit = pl.form == Manifest.Place.Form.FILE ? f.equals(pl.src)
                            : pl.form == Manifest.Place.Form.DIRECTORY ? f.startsWith(pl.src) : Glob.matches(pl.src, f);
                    if (!hit) continue;
                    n++;
                    put(writes, pl.form == Manifest.Place.Form.FILE ? pl.dest : pl.dest + f.substring(prefix.length()), archive, f);
                }
                if (n == 0 && pl.form != Manifest.Place.Form.GLOB) {
                    throw new PackageException(PackageException.Kind.INVALID_PACKAGE, c.source.toString(),
                            "The " + a.type + " asset of " + c.identity + " has no file " + (pl.form == Manifest.Place.Form.FILE
                                    ? "'" + pl.src + "'" : "below '" + pl.src + "'"));
                }
            }
        }
        boolean installHooks = !skipInstallHooks.contains(me);
        if (installHooks) hooks(e.preInstall, c.identity, "pre_install");
        List<String> owned = new ArrayList<>();
        boolean wroteFiles = false;
        overrides.remove(me);
        for (Map.Entry<String, Object[]> w : writes.entrySet()) {
            PackageException.checkCancel(cancel);
            Http.progress(listener, "place:" + c.identity, ProgressStage.PLACE, c.identity, ProgressUnit.FILES, owned.size(), writes.size(), false);
            String dest = w.getKey();
            boolean own = (Boolean) w.getValue()[2];
            // The package whose file this write overrides; it is written even if it matches preserve.
            String overridden = checkWrite(dest, own ? c.identity : null);
            boolean exists = kind(dest) == FILE;
            if (overridden == null && exists && matchesAny(e.preserve, dest)) continue;
            if (!restoreMissing || !exists) {
                if (overridden != null && exists) saveOverride(c.identity, dest, overridden);
                createParents(dest);
                write(dest, (Archive) w.getValue()[0], (String) w.getValue()[1]);
                wroteFiles = true;
            }
            if (!own) continue;
            addOwner(dest, c.identity);
            owned.add(dest);
        }
        if (e.hasPacks() && (!restoreMissing || wroteFiles)) {
            packs.sort((x, y) -> x.id.compareTo(y.id));
            installedPacks.put(me, packs);
        }
        Http.progress(listener, "place:" + c.identity, ProgressStage.PLACE, c.identity, ProgressUnit.FILES, writes.size(), writes.size(), true);
        if (installHooks) hooks(e.postInstall, c.identity, "post_install");
        return owned;
    }

    /** Adds a write, the later one winning; '.'-segments and empty segments of archive paths are dropped. */
    private static void put(Map<String, Object[]> writes, String dest, Archive a, String src) {
        put(writes, dest, a, src, true);
    }

    private static void put(Map<String, Object[]> writes, String dest, Archive a, String src, boolean owned) {
        StringBuilder b = new StringBuilder();
        for (String s : dest.split("/")) if (!s.isEmpty() && !s.equals(".")) b.append(b.length() == 0 ? "" : "/").append(s);
        if (b.length() == 0) return;
        writes.remove(b.toString());
        writes.put(b.toString(), new Object[] {a, src, owned});
    }

    /** Plans the writes of the Bedrock content asset i (lip-workspace(7), "Bedrock content"). */
    private void bedrock(Resolver r, Resolver.Candidate c, int i, Manifest.Asset a, Archive archive,
                         Map<String, Object[]> writes, List<BedrockHelper.Pack> packs) throws PackageException {
        List<String> files = archive.files();
        switch (a.type) {
            case "mcpack": {
                String dir = BedrockHelper.shallowest(BedrockHelper.dirsOf(files, BedrockHelper.MANIFEST));
                BedrockHelper.Pack pack = dir == null ? null : readPack(archive, dir);
                if (pack == null) throw notBedrock(c, i, a, "has no manifest.json of a pack (a JSON object with header.uuid, a UUID, and header.version)");
                addPack(archive, pack, writes, packs);
                break;
            }
            case "mcaddon": {
                int found = 0;
                List<String> nested = new ArrayList<>();
                for (String f : files) if (f.toLowerCase(Locale.ROOT).endsWith(".mcpack")) nested.add(f);
                Collections.sort(nested);
                for (String name : nested) {
                    Archive n;
                    try {
                        n = Archive.nested(archive, name, "The file '" + name + "' of asset " + i + " (" + a.describe() + ") of " + c.identity, cacheDir);
                    } catch (PackageException e) {
                        throw new PackageException(e.kind, c.source.toString(), "Cannot install " + c.identity + ": " + e.getMessage()
                                + ". Report this to the author of the package.", e);
                    }
                    r.hold(n);
                    String dir = BedrockHelper.shallowest(BedrockHelper.dirsOf(n.files(), BedrockHelper.MANIFEST));
                    BedrockHelper.Pack pack = dir == null ? null : readPack(n, dir);
                    if (pack == null) throw notBedrock(c, i, a, "holds '" + name + "', which has no manifest.json of a pack");
                    addPack(n, pack, writes, packs);
                    found++;
                }
                List<String> dirs = BedrockHelper.dirsOf(files, BedrockHelper.MANIFEST);
                dirs.sort((x, y) -> BedrockHelper.depth(x) != BedrockHelper.depth(y) ? BedrockHelper.depth(x) - BedrockHelper.depth(y) : x.compareTo(y));
                List<String> packDirs = new ArrayList<>();
                for (String dir : dirs) {
                    if (dir.isEmpty()) continue;
                    boolean below = false;
                    for (String pd : packDirs) below |= dir.startsWith(pd + "/");
                    if (below) continue;
                    BedrockHelper.Pack pack = readPack(archive, dir);
                    if (pack == null) continue;
                    packDirs.add(dir);
                    addPack(archive, pack, writes, packs);
                    found++;
                }
                if (found == 0) throw notBedrock(c, i, a, "holds no pack (a .mcpack file, or a directory with the manifest.json of a pack)");
                break;
            }
            default: { // mcworld
                if (layout.worlds() == null || layout.worlds().isEmpty()) {
                    String why = layout.worldsUnavailableReason() != null && !layout.worldsUnavailableReason().isEmpty()
                            ? layout.worldsUnavailableReason()
                            : "needs a worlds directory, which this workspace has none of";
                    throw new PackageException(PackageException.Kind.INVALID_WORKSPACE, c.source.toString(),
                            "Cannot install " + c.identity + ": asset " + i + " (" + a.describe() + ") " + why);
                }
                String world = BedrockHelper.shallowest(BedrockHelper.dirsOf(files, BedrockHelper.LEVEL_DAT));
                if (world == null) throw notBedrock(c, i, a, "has no level.dat of a world");
                String prefix = world.isEmpty() ? "" : world + "/";
                String levelName = "";
                if (archive.isFile(prefix + BedrockHelper.LEVEL_NAME)) {
                    try {
                        levelName = BedrockHelper.firstLine(archive.open(prefix + BedrockHelper.LEVEL_NAME));
                    } catch (IOException e) {
                        throw Journal.io("Cannot read " + prefix + BedrockHelper.LEVEL_NAME + " of an archive", e);
                    }
                }
                String directory = layout.worlds() + "/" + BedrockHelper.worldName(levelName, a.embedded() ? a.src : a.urls.get(0));
                assetWorlds.add(directory);
                if (kind(directory) != NONE) return;
                for (String f : files) {
                    if (f.startsWith(prefix)) put(writes, directory + "/" + f.substring(prefix.length()), archive, f, false);
                }
            }
        }
    }

    private static BedrockHelper.Pack readPack(Archive archive, String dir) throws PackageException {
        try {
            byte[] m = archive.read(dir.isEmpty() ? BedrockHelper.MANIFEST : dir + "/" + BedrockHelper.MANIFEST);
            return m == null ? null : BedrockHelper.pack(m, dir);
        } catch (IOException e) {
            throw Journal.io("Cannot read the manifest.json of a pack", e);
        }
    }

    /** Writes a pack into each of its pack directories; behavior and resource packs become packs of the package. */
    private void addPack(Archive archive, BedrockHelper.Pack pack, Map<String, Object[]> writes, List<BedrockHelper.Pack> packs) {
        String prefix = pack.dir.isEmpty() ? "" : pack.dir + "/";
        List<String> targets = new ArrayList<>();
        if (pack.behavior) targets.add(layout.behaviorPacks() + "/" + pack.id + "/");
        if (pack.resource) targets.add(layout.resourcePacks() + "/" + pack.id + "/");
        if (pack.skin && layout.skinPacks() != null) targets.add(layout.skinPacks() + "/" + pack.id + "/");
        for (String t : targets) {
            for (String f : archive.files()) if (f.startsWith(prefix)) put(writes, t + f.substring(prefix.length()), archive, f);
        }
        if (pack.behavior || pack.resource) {
            packs.removeIf(q -> q.id.equals(pack.id));
            packs.add(pack);
        }
    }

    private static PackageException notBedrock(Resolver.Candidate c, int i, Manifest.Asset a, String reason) {
        return new PackageException(PackageException.Kind.INVALID_PACKAGE, c.source.toString(), "Cannot install " + c.identity
                + ": asset " + i + " (" + a.describe() + ") " + reason + ", so nothing was changed. Report this to the"
                + " author of the package.");
    }

    /**
     * The level name of a server workspace: the value of the property {@code level-name} of {@code server.properties}
     * at the workspace root, trimmed; {@code Bedrock level} when the file, the property or its value is missing or empty.
     */
    String levelName() throws PackageException {
        File f = new File(root, "server.properties");
        if (f.isFile()) {
            try {
                for (String line : new String(java.nio.file.Files.readAllBytes(f.toPath()), java.nio.charset.StandardCharsets.UTF_8).split("\r?\n")) {
                    if (line.startsWith("#")) continue;
                    int eq = line.indexOf('=');
                    if (eq < 0 || !line.substring(0, eq).trim().equals("level-name")) continue;
                    String v = line.substring(eq + 1).trim();
                    if (v.isEmpty()) return "Bedrock level";
                    if (v.equals(".") || v.equals("..") || v.contains("/") || v.contains("\\")) {
                        throw new PackageException(PackageException.Kind.INVALID_WORKSPACE, null, "The level-name " + v
                                + " of server.properties is not the name of a directory of " + layout.worlds());
                    }
                    return v;
                }
            } catch (IOException e) {
                throw Journal.io("Cannot read server.properties", e);
            }
        }
        return "Bedrock level";
    }

    /**
     * Activating packs (lip-workspace(7), "Bedrock content"), once per operation after its uninstalls and installs:
     * the pack lists of every world of the layout and of each world of an "mcworld" asset drop the packs of
     * packages uninstalled and not installed again, and list the packs of the packages installed.
     */
    void activatePacks() throws PackageException {
        if (layout.unavailable() != null || installedPacks.isEmpty() && removedPacks.isEmpty()) return;
        Set<String> targets = new LinkedHashSet<>();
        if (!layout.targetWorlds().isEmpty()) {
            targets.addAll(layout.targetWorlds());
        } else if (layout.isServer()) {
            targets.add(layout.worlds() + "/" + levelName());
        } else if (layout.worlds() != null && !layout.worlds().isEmpty() && kind(layout.worlds()) == DIR) {
            for (String name : list(layout.worlds())) if (kind(layout.worlds() + "/" + name) == DIR) targets.add(layout.worlds() + "/" + name);
        }
        targets.addAll(assetWorlds);
        Set<String> gone = new HashSet<>();
        for (Map.Entry<String, List<String[]>> p : removedPacks.entrySet()) {
            if (installedPacks.containsKey(p.getKey())) continue;
            for (String[] pack : p.getValue()) gone.add(pack[1] + Resolver.key(pack[0]));
        }
        for (String world : targets) {
            for (boolean behavior : new boolean[] {true, false}) {
                PackageException.checkCancel(cancel);
                String file = world + "/" + (behavior ? BedrockHelper.WORLD_BEHAVIOR_PACKS : BedrockHelper.WORLD_RESOURCE_PACKS);
                int k = kind(file);
                if (k == DIR) throw conflict(file + " is a directory in the workspace");
                if (k == FILE && journal == null && simulated.containsKey(file)) continue; // written by this operation
                JsonArray list = new JsonArray();
                if (k == FILE) {
                    try {
                        list = BedrockHelper.lenientArray(Files.readAllBytes(Journal.resolve(root, file).toPath()));
                    } catch (IOException e) {
                        throw Journal.io("Cannot read " + file, e);
                    }
                    if (list == null) {
                        throw new PackageException(PackageException.Kind.INVALID_WORKSPACE, null, "Cannot activate packs: " + file
                                + " is not a JSON array");
                    }
                }
                JsonArray old = list.deepCopy();
                String kindKey = behavior ? "b" : "r";
                for (int i = list.size() - 1; i >= 0; i--) {
                    String id = packId(list.get(i));
                    if (id != null && gone.contains(kindKey + Resolver.key(id))) list.remove(i);
                }
                for (List<BedrockHelper.Pack> packs : installedPacks.values()) {
                    for (BedrockHelper.Pack pack : packs) {
                        if (behavior ? !pack.behavior : !pack.resource) continue;
                        JsonObject member = null;
                        for (JsonElement m : list) {
                            String id = packId(m);
                            if (id != null && id.equalsIgnoreCase(pack.id)) {
                                member = m.getAsJsonObject();
                                break;
                            }
                        }
                        if (member == null) {
                            member = new JsonObject();
                            member.addProperty("pack_id", pack.id);
                            list.add(member);
                        }
                        member.add("version", pack.version.deepCopy());
                    }
                }
                if (list.equals(old)) continue;
                createParents(file);
                byte[] data = new GsonBuilder().setPrettyPrinting().create().toJson(list).getBytes(java.nio.charset.StandardCharsets.UTF_8);
                if (journal == null) simulated.put(file, FILE);
                else journal.writeFile(file, new ByteArrayInputStream(data));
            }
        }
    }

    private static String packId(JsonElement m) {
        if (m == null || !m.isJsonObject()) return null;
        JsonElement id = m.getAsJsonObject().get("pack_id");
        return id != null && id.isJsonPrimitive() && id.getAsJsonPrimitive().isString() ? id.getAsString() : null;
    }

    /**
     * The write rules of workspace 4, and a file never replaces a directory or goes below a file; me is the identity
     * of the package that writes it, or null for a file no package owns. Returns the identity of the package whose
     * file the write overrides, or null.
     */
    private String checkWrite(String dest, String me) throws PackageException {
        String low = Resolver.key(dest); // .LIP names .lip on a case-insensitive file system (shared storage)
        if (low.equals(Journal.DIR) || low.startsWith(Journal.DIR + "/")) throw conflict("A package cannot write " + dest);
        if (!Journal.safe(dest, outside)) throw conflict("A package cannot write " + dest);
        String owner = ownerOf(dest), overridden = null;
        if (owner != null && me != null && !Resolver.key(owner).equals(Resolver.key(me))) {
            Set<String> may = overridable.get(Resolver.key(me));
            if (may == null || !may.contains(Resolver.key(owner))) {
                throw conflict(me + " cannot write " + dest + ", which is owned by " + owner + ": uninstall " + owner
                        + " first, or ask the authors of the packages to resolve the conflict");
            }
            overridden = owner;
        }
        if (kind(dest) == DIR) throw conflict(dest + " is a directory in the workspace");
        for (int i = firstParentEnd(dest); i >= 0; i = dest.indexOf('/', i + 1)) {
            if (kind(dest.substring(0, i)) == FILE) throw conflict(dest.substring(0, i) + " is not a directory in the workspace");
        }
        return overridden;
    }

    // Owners of files (lip-workspace(7), "Installing and uninstalling").

    /** The identity of the active owner of a path; null when no package owns it. */
    private String ownerOf(String path) {
        List<String> stack = owners.get(path);
        return stack == null ? null : stack.get(stack.size() - 1);
    }

    /** Makes the package the active owner of the path, above the packages that own it already. */
    private void addOwner(String path, String identity) {
        List<String> stack = owners.computeIfAbsent(path, k -> new ArrayList<>());
        String key = Resolver.key(identity);
        stack.removeIf(o -> Resolver.key(o).equals(key));
        stack.add(identity);
    }

    /** Removes the package (lowercase identity) from the owners of the path: the owner below it owns it again. */
    private void releaseOwner(String path, String key) {
        List<String> stack = owners.get(path);
        if (stack == null) return;
        stack.removeIf(o -> Resolver.key(o).equals(key));
        if (stack.isEmpty()) owners.remove(path);
    }

    // Overrides (lip-workspace(7), "Installing and uninstalling"; state.json(5), "overrides").

    /** {@code .lip/overrides}: the saved copies of overridden files, each named by the SHA-256 of its content. */
    static final String OVERRIDES = Journal.DIR + "/overrides";

    /** Whether the workspace is on Windows, where files have no executable bit. */
    private static boolean windows() {
        return File.separatorChar == '\\';
    }

    /**
     * Saves a copy of the existing file {@code path}, which the package {@code identity} overrides, as
     * {@code .lip/overrides/<sha256>} (through a temporary file renamed into place), and records the override. The
     * copy is made outside the journal: copies that no package of the state file refers to are deleted when the
     * operation completes or is undone ({@link #pruneOverrides}). While planning, nothing is saved.
     */
    private void saveOverride(String identity, String path, String owner) throws PackageException {
        if (journal == null) return;
        listener.info(identity + " overrides " + path + " of " + owner);
        File file = Journal.resolve(root, path), dir = new File(root, OVERRIDES);
        String hash;
        boolean executable = false;
        File tmp = null;
        try {
            if (!dir.isDirectory() && !dir.mkdirs()) throw new IOException("cannot create " + dir);
            tmp = File.createTempFile(".override", ".tmp", dir);
            MessageDigest sha;
            try {
                sha = MessageDigest.getInstance("SHA-256");
            } catch (NoSuchAlgorithmException e) {
                throw new IOException(e);
            }
            try (InputStream in = new DigestInputStream(Files.newInputStream(file.toPath()), sha)) {
                Files.copy(in, tmp.toPath(), StandardCopyOption.REPLACE_EXISTING);
            }
            StringBuilder b = new StringBuilder();
            for (byte x : sha.digest()) b.append(String.format(Locale.ROOT, "%02x", x));
            hash = b.toString();
            if (!windows()) {
                try {
                    executable = Files.getPosixFilePermissions(file.toPath()).contains(PosixFilePermission.OWNER_EXECUTE);
                } catch (UnsupportedOperationException ignored) {
                    // no POSIX permissions: not executable
                }
            }
            File backup = new File(dir, hash);
            if (backup.isFile() && Arrays.equals(Files.readAllBytes(backup.toPath()), Files.readAllBytes(tmp.toPath()))) {
                Files.delete(tmp.toPath());
            } else {
                Files.move(tmp.toPath(), backup.toPath(), StandardCopyOption.REPLACE_EXISTING, StandardCopyOption.ATOMIC_MOVE);
            }
            tmp = null;
        } catch (IOException e) {
            throw Journal.io("Cannot install " + identity + ": cannot save a copy of " + path + ", which it overrides", e);
        } finally {
            if (tmp != null) tmp.delete();
        }
        JsonArray list = overrides.computeIfAbsent(Resolver.key(identity), k -> new JsonArray());
        for (int i = list.size() - 1; i >= 0; i--) {
            if (list.get(i).getAsJsonObject().get("path").getAsString().equals(path)) list.remove(i);
        }
        list.add(new StateFile.Override(path, owner, hash, executable).toJson());
    }

    /**
     * Restores the file that the package {@code identity} being uninstalled overrode from its saved copy, with its
     * executable bit off Windows; when the copy is missing, the overriding file is deleted instead.
     */
    private void restore(String identity, StateFile.Override o) throws PackageException {
        File backup = new File(new File(root, OVERRIDES), o.backup);
        if (!SHA256.matcher(o.backup).matches() || !backup.isFile()) {
            listener.warning("The saved copy of " + o.path + " of " + o.owner + " is missing; deleting the file of "
                    + identity + " instead");
            if (kind(o.path) == FILE) delete(o.path);
            return;
        }
        if (kind(o.path) == DIR) throw conflict(o.path + " is a directory in the workspace");
        createParents(o.path);
        if (journal == null) {
            simulated.put(o.path, FILE);
            return;
        }
        try {
            journal.writeFile(o.path, Files.newInputStream(backup.toPath()));
        } catch (IOException e) {
            throw Journal.io("Cannot uninstall " + identity + ": cannot restore " + o.path, e);
        }
        if (!windows()) {
            Set<PosixFilePermission> mode = PosixFilePermissions.fromString(o.executable ? "rwxr-xr-x" : "rw-r--r--");
            try {
                Files.setPosixFilePermissions(Journal.resolve(root, o.path).toPath(), mode);
            } catch (IOException | UnsupportedOperationException e) {
                listener.warning("Cannot set the mode of " + o.path + ": " + e);
            }
        }
    }

    private static final java.util.regex.Pattern SHA256 = java.util.regex.Pattern.compile("[0-9a-f]{64}");

    /**
     * Deletes the files of {@code .lip/overrides} that no package of {@code state} refers to, and the directory once
     * it is empty; what cannot be deleted stays, with a warning.
     */
    static void pruneOverrides(File root, StateFile state, Reporter listener) {
        File dir = new File(root, OVERRIDES);
        String[] names = dir.list();
        if (names == null) return;
        Set<String> referenced = new HashSet<>();
        if (state != null) {
            for (StateFile.Pkg p : state.packages) for (StateFile.Override o : p.overrides()) referenced.add(Resolver.key(o.backup));
        }
        int left = 0;
        for (String name : names) {
            File f = new File(dir, name);
            if (f.isDirectory() || referenced.contains(Resolver.key(name))) {
                left++;
            } else if (!f.delete()) {
                left++;
                listener.warning("Cannot delete the copy of an overridden file " + f);
            }
        }
        if (left == 0 && !dir.delete() && dir.exists()) listener.warning("Cannot delete " + dir);
    }

    private static PackageException conflict(String message) {
        return new PackageException(PackageException.Kind.CONFLICT, null, message);
    }

    static boolean matchesAny(List<String> globs, String path) {
        for (String g : globs) if (Glob.matches(g, path)) return true;
        return false;
    }

    // The workspace: simulated while planning, else on disk through the journal.

    private int firstParentEnd(String path) {
        for (String dir : outside) {
            if (path.startsWith(dir + "/")) return dir.length();
        }
        return path.indexOf('/');
    }

    /** NONE, FILE (a link too) or DIR; NONE below anything but a directory. */
    private int kind(String path) {
        Integer k = simulated.get(path);
        if (k != null) return k;
        int slash = path.lastIndexOf('/');
        if (slash > 0 && !outside.contains(path) && kind(path.substring(0, slash)) != DIR) return NONE;
        File f = Journal.resolve(root, path);
        return Files.isDirectory(f.toPath(), LinkOption.NOFOLLOW_LINKS) ? DIR : Files.exists(f.toPath(), LinkOption.NOFOLLOW_LINKS) ? FILE : NONE;
    }

    /** The names in a directory, sorted. */
    private List<String> list(String dir) {
        List<String> names = new ArrayList<>();
        String[] onDisk = dir.isEmpty() || kind(dir) == DIR ? Journal.resolve(root, dir).list() : null;
        if (onDisk != null) names.addAll(Arrays.asList(onDisk));
        String prefix = dir.isEmpty() ? "" : dir + "/";
        for (String p : simulated.keySet()) {
            if (p.startsWith(prefix) && p.indexOf('/', prefix.length()) < 0 && !names.contains(p.substring(prefix.length()))) {
                names.add(p.substring(prefix.length()));
            }
        }
        names.removeIf(n -> kind(prefix + n) == NONE);
        names.sort(null);
        return names;
    }

    private void mkdir(String path) throws PackageException {
        if (journal == null) {
            simulated.put(path, DIR);
        } else if (isOutside(path) && !Journal.below(path, outside)) {
            File f = Journal.resolve(root, path);
            if (!outside.contains(path) || !f.mkdirs() && !Files.isDirectory(f.toPath(), LinkOption.NOFOLLOW_LINKS)) {
                throw Journal.io("Cannot create the directory " + path, null);
            }
        } else {
            journal.createDirectory(path);
        }
    }

    /** Whether a path leaves the workspace (it starts with '..'). */
    private static boolean isOutside(String path) {
        return path.equals("..") || path.startsWith("../");
    }

    private void write(String path, Archive a, String src) throws PackageException {
        if (journal == null) {
            simulated.put(path, FILE);
            return;
        }
        try {
            journal.writeFile(path, a.open(src));
        } catch (IOException e) {
            throw Journal.io("Cannot read " + src + " of an archive", e);
        }
    }

    /** Deletes a file; the directories above it, except {@code mods}, go when the operation completes if empty. */
    private void delete(String path) throws PackageException {
        if (!Journal.safe(path, outside)) throw conflict("A package operation cannot delete " + path);
        if (journal == null) simulated.put(path, NONE);
        else journal.deleteFile(path);
        if (path.indexOf('/') > 0) deleteOnCommit(path.substring(0, path.lastIndexOf('/')));
    }

    /** Records {@code dir} and the directories above it, except {@code mods}, for deletion at completion when empty. */
    private void deleteOnCommit(String dir) throws PackageException {
        for (int i = dir.length(); journal != null && i > 0; i = dir.lastIndexOf('/', i - 1)) {
            String d = dir.substring(0, i);
            // Never a directory of the layout beside the workspace, nor anything above it.
            if (isOutside(d) && !Journal.below(d, outside)) break;
            if (!d.equals(MODS)) journal.deleteDirectoryOnCommit(d);
        }
    }

    /**
     * Runs hook commands (lip-workspace(7), "Running programs") through the host's {@link CommandRunner}, in the
     * workspace, with no variables added to the host's environment. Its standard output goes to the log as info lines
     * and its standard error as warnings. An exit code other than 0 is a failure, and so is a command when the host
     * runs none; cancelling ends the command (the host's runner does).
     */
    private void hooks(List<String> commands, String pkg, String member) throws PackageException {
        if (!runHooks || commands.isEmpty()) return;
        String bar = "script:" + pkg + ":" + member;
        for (int i = 0; i < commands.size(); i++) {
            String command = commands.get(i);
            PackageException.checkCancel(cancel);
            listener.info(pkg + " " + member + ": " + command);
            Http.progress(listener, bar, ProgressStage.SCRIPTS, pkg, ProgressUnit.COMMANDS, i, commands.size(), false);
            if (runner == null) {
                throw new PackageException(PackageException.Kind.HOOK_FAILED, pkg, "Cannot run the " + member
                        + " hook command of " + pkg + ": " + HostInternals.appName() + " runs no commands");
            }
            int exit;
            try {
                exit = runner.run(root, command, Collections.<String, String>emptyMap(), listener, cancel);
            } catch (org.levimc.lip.LipException e) {
                PackageException.checkCancel(cancel);
                throw new PackageException(PackageException.Kind.HOOK_FAILED, pkg, "A hook command of " + pkg + " failed: "
                        + e.getMessage(), e);
            }
            PackageException.checkCancel(cancel);
            if (exit != 0) {
                throw new PackageException(PackageException.Kind.HOOK_FAILED, pkg,
                        "The " + member + " hook command of " + pkg + " exited with " + exit + ": " + command);
            }
        }
        Http.progress(listener, bar, ProgressStage.SCRIPTS, pkg, ProgressUnit.COMMANDS, commands.size(),
                commands.size(), true);
    }
}

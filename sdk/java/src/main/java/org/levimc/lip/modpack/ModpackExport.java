package org.levimc.lip.modpack;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.levimc.lip.ids.Ids;
import org.levimc.lip.internal.BedrockHelper;
import org.levimc.lip.internal.LegacyVariantsCore;
import org.levimc.lip.internal.SourceChecks;
import org.levimc.lip.internal.content.ContentPackages;
import org.levimc.lip.packagefile.Asset;
import org.levimc.lip.packagefile.Dependency;
import org.levimc.lip.packagefile.Entry;
import org.levimc.lip.packagefile.PackageFile;
import org.levimc.lip.packagefile.StateFile;
import org.levimc.lip.packagefile.StatePackage;
import org.levimc.lip.versions.GameVersion;

import java.io.BufferedReader;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.io.InterruptedIOException;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collection;
import java.util.Collections;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;
import java.util.zip.CRC32;
import java.util.zip.ZipEntry;
import java.util.zip.ZipOutputStream;

/**
 * Exports an instance as a modpack (LiteLDev/LeviLauncher#311, LiteLDev/lip#513): a ZIP archive with {@code lip.toml}
 * at its root, shared as a {@code .mcmodpack} file. Every export is a modpack: its entry depends on "@modpack",
 * on the game version of the instance (the game dependency, as a.b.c: {@code github.com/LiteLDev/minecraft} for a
 * client instance, whose entry has the side "client", and {@code github.com/LiteLDev/minecraft#<build hint>} for a
 * server workspace, whose entry has the side "server"; never the legacy {@code bds}) and on LeviLamina when the instance has it. Every package installed from a
 * remote repository (a GitHub id, curseforge.com/*, LeviLamina) is not bundled but becomes an exact-version dependency
 * ({@code ModpackDependency}); only local content is embedded. Content packages ({@code levimc.internal/...}) and content no
 * package installed become embedded assets, never dependencies or files: mod folders as {@code mcmod}, packs as
 * {@code mcpack}, add-ons as {@code mcaddon} and worlds as {@code mcworld} (each with {@code src}). The files of other
 * packages installed from a file or URL go under {@code files/}, and the configuration of every mod under
 * {@code config/mcmod/} (also listed in {@code preserve}), in lip's layout
 * ({@code content/mcmod|mcpack|mcaddon|mcworld/}). Game files and {@code .lip/} are never bundled. What can be left
 * out is chosen by the set of the ids of the items and dependencies left out.
 */
final class ModpackExport {
    static final String LEVILAMINA_ID = SourceChecks.LEVILAMINA;
    /** lip's layout (lip-pkg(1), "Exporting a modpack"), which LeviLauncher writes too. */
    static final String PACKS = "content/mcpack/", WORLDS = "content/mcworld/", FILES = "files/", CONFIG = "config/mcmod/";
    static final String MOD_ASSETS = "content/mcmod/", ADDONS = "content/mcaddon/";
    private static final String MODS = "mods", META_DIR = ".lip";
    /** What a short dependency key stands after (lip-package(7), "Dependency kinds"). */
    private static final String SHORT_PREFIX = "github.com/LiteLDev/";

    private ModpackExport() {
    }

    /** An installed package as an export sees it. */
    public static final class Pkg {
        final String identity, id, version;
        final boolean explicit, remote;
        final List<String> files;
        final Collection<String> deps;
        /** Where its mcworld assets come from (the src or first url), which names the worlds it wrote. */
        final List<String> worlds;

        public Pkg(String identity, String version, boolean explicit, boolean remote, List<String> files, Collection<String> deps) {
            this(identity, version, explicit, remote, files, deps, Collections.<String>emptyList());
        }

        public Pkg(String identity, String version, boolean explicit, boolean remote, List<String> files, Collection<String> deps,
                   List<String> worlds) {
            this.identity = identity;
            int hash = identity.indexOf('#');
            this.id = hash < 0 ? identity : identity.substring(0, hash);
            this.version = version;
            this.explicit = explicit;
            this.remote = remote;
            this.files = files;
            this.deps = deps;
            this.worlds = worlds;
        }

        static List<Pkg> of(StateFile state) {
            List<Pkg> out = new ArrayList<>();
            for (StatePackage p : state.packages()) {
                String identity = Ids.identity(p.manifest().id(), p.variant());
                boolean remote = isRemoteRef(p.ref());
                Entry entry = p.manifest().selectEntry(p.variant(), state.side(), state.platform());
                List<String> deps = new ArrayList<>();
                List<String> worlds = new ArrayList<>();
                if (entry != null) {
                    for (Dependency d : entry.deps()) deps.add(d.key());
                    for (Asset a : entry.assets()) {
                        if (!"mcworld".equals(a.type())) continue;
                        if (a.src() != null) worlds.add(a.src());
                        else if (!a.urls().isEmpty()) worlds.add(a.urls().get(0));
                    }
                }
                out.add(new Pkg(identity, p.manifest().version(), p.explicit(), remote, p.files(), deps, worlds));
            }
            return out;
        }

        private static boolean isRemoteRef(String ref) {
            if (ref == null || ref.isEmpty()) return false;
            return !ref.startsWith("https://") && !ref.startsWith("/") && !ref.regionMatches(true, 0, "file:", 0, 5);
        }
    }

    /**
     * Reads what exporting the instance at {@code root} shares (see {@link Modpack#plan(File, Engine.State,
     * GameVersion, File, Cancel)}): its packages (in installation order), the platform of the exported entry, its game
     * data {@code gameData} (null: no worlds and packs are shared) and its game. Throws IllegalArgumentException
     * when there is no game, or its build hint is not "", "windows" or "linux".
     */
    public static ModpackPlan plan(File root, List<Pkg> packages, String platform, File gameData, GameVersion game) {
        return plan(root, packages, platform, gameData, null, game);
    }

    public static ModpackPlan plan(File root, List<Pkg> packages, String platform, File gameData, PlanOptions options, GameVersion game) {
        if (game == null) throw new IllegalArgumentException("the workspace has no game, which a modpack depends on");
        String hint = game.buildHint();
        if (!(hint.isEmpty() || hint.equals("windows") || hint.equals("linux"))) {
            throw new IllegalArgumentException("the build of the game '" + hint + "' is not \"\", \"windows\" or \"linux\"");
        }
        ModpackPlan plan = new ModpackPlan(root, platform, game);
        Set<String> remoteDirs = new HashSet<>(), localFiles = new HashSet<>();
        Map<String, Pkg> remotes = new LinkedHashMap<>();
        Map<String, String> dirOwner = new HashMap<>(); // folded top-two-segment directory -> remote identity
        List<Pkg> locals = new ArrayList<>(), contents = new ArrayList<>();
        for (Pkg p : packages) {
            if (ContentPackages.isContent(p.id)) {
                // A content package is embedded as the content it installed, found below like content of no package.
                contents.add(p);
                continue;
            }
            if (!p.remote) {
                locals.add(p);
                for (String f : p.files) localFiles.add(fold(f));
                continue;
            }
            remotes.put(fold(p.id), p);
            for (String f : p.files) {
                for (String d : parents(f)) {
                    remoteDirs.add(fold(d));
                    if (!dirOwner.containsKey(fold(d))) dirOwner.put(fold(d), p.identity);
                }
            }
        }

        // Dependencies: every explicit remote package, those a bundled package needs, and LeviLamina.
        Set<String> pinned = new HashSet<>();
        List<ModpackDependency> deps = new ArrayList<>();
        for (Pkg p : packages) if (p.explicit && p.remote && !ContentPackages.isContent(p.id)) pin(plan, deps, pinned, p);
        for (Pkg p : locals) {
            for (String d : p.deps) {
                if (d.startsWith("@")) continue; // a fake dependency (@modpack, @library, ...) names no package
                int hash = d.indexOf('#');
                String location = hash < 0 ? d : d.substring(0, hash);
                if (location.indexOf('/') < 0) location = SHORT_PREFIX + location; // a short key
                Pkg r = remotes.get(fold(location));
                if (r != null) pin(plan, deps, pinned, r);
            }
        }
        Pkg loader = remotes.get(fold(LEVILAMINA_ID));
        if (loader != null) pin(plan, deps, pinned, loader);
        deps.sort((a, b) -> Boolean.compare(!isLoader(a.identity()), !isLoader(b.identity())));
        plan.dependencies().addAll(deps);
        for (ModpackDependency d : deps) {
            plan.items().add(new ModpackItem(d.id(), Kind.DEPENDENCY, LegacyVariantsCore.displayIdentity(d.identity()),
                    d.range(), 0, Collections.<String>emptyList(), d.required(), null));
        }

        // Mods: a folder no remote or other local package installed is embedded as an mcmod (but its configuration);
        // every mod's configuration.
        List<ModpackItem> configs = new ArrayList<>();
        File mods = new File(root, MODS);
        Set<String> archived = new HashSet<>();
        for (String folder : subdirs(mods)) {
            File dir = new File(mods, folder);
            String rel = MODS + "/" + folder;
            List<String> modConfigs = modConfigFiles(dir);
            boolean remote = remoteDirs.contains(fold(rel)), local = !remote && ownsBelow(localFiles, rel);
            String owner = null;
            if (remote) {
                String o = dirOwner.get(fold(rel));
                if (o != null && pinned.contains(fold(o))) owner = "dependency:" + o;
            } else if (!local) {
                ModpackItem mod = new ModpackItem(folder, Kind.MOD, folder, modVersion(dir), 0, null, dir);
                mod.asset = "mcmod";
                Set<String> skip = new HashSet<>(modConfigs);
                for (String f : walk(dir)) {
                    if (skip.contains(f)) continue;
                    mod.files.add(rel + "/" + f);
                    mod.size += new File(dir, f).length();
                }
                mod.archivePath = unique(archived, MOD_ASSETS, ContentPackages.modName(folder), ".mcmod");
                plan.items().add(mod);
                owner = mod.id();
            } else {
                for (Pkg p : locals) if (ownsBelow(lower(p.files), rel)) owner = Kind.FILE.value() + ":" + p.identity;
            }
            if (modConfigs.isEmpty()) continue;
            ModpackItem config = new ModpackItem(folder, Kind.CONFIG, folder, null, 0, owner, null);
            for (String c : modConfigs) {
                config.files.add(rel + "/" + c);
                config.size += new File(dir, c).length();
            }
            configs.add(config);
        }

        // Local packages: their files, but neither configuration nor .lip/.
        for (Pkg p : locals) {
            ModpackItem it = new ModpackItem(p.identity, Kind.FILE, p.identity, p.version, 0, null, null);
            for (String f : p.files) {
                File file = new File(root, f);
                if (isConfigPath(f) || f.equals(META_DIR) || f.startsWith(META_DIR + "/") || !file.isFile()) continue;
                it.files.add(f);
                it.size += file.length();
            }
            if (!it.files.isEmpty()) plan.items().add(it);
        }
        plan.items().addAll(configs);

        // Addons: the packs a content package of an addon installed, embedded together as an mcaddon.
        Set<String> addonDirs = new HashSet<>();
        List<ModpackItem> addons = new ArrayList<>();
        for (Pkg p : contents) {
            if (ContentPackages.typeOfId(p.id) != ContentPackages.Type.ADDON) continue;
            String key = p.id.substring(p.id.lastIndexOf('/') + 1);
            List<String> dirs = packDirs(p.files);
            ModpackItem it = new ModpackItem(p.identity, addonKind(dirs), LegacyVariantsCore.displayIdentity(p.identity), p.version, 0, null, null);
            it.asset = "mcaddon";
            Set<String> ids = new HashSet<>();
            for (String d : dirs) {
                addonDirs.add(fold(d));
                File dir = new File(root, d);
                BedrockHelper.Pack pack = readPack(dir);
                if (pack == null || !ids.add(pack.id)) continue;
                it.dirs.add(dir);
                it.size += dirSize(dir);
            }
            if (it.dirs.isEmpty()) continue;
            it.archivePath = unique(archived, ADDONS, key, ".mcaddon");
            addons.add(it);
        }

        // Packs and worlds no remote package installed (a content package's too).
        Set<String> contentWorlds = new HashSet<>();
        for (Pkg p : contents) {
            if (ContentPackages.typeOfId(p.id) == ContentPackages.Type.WORLD) contentWorlds.add(fold(p.id.substring(p.id.lastIndexOf('/') + 1)));
        }
        File bpDir = options != null && !options.behaviorPacks().isEmpty() ? new File(options.behaviorPacks())
                : gameData != null ? new File(gameData, "behavior_packs") : null;
        File rpDir = options != null && !options.resourcePacks().isEmpty() ? new File(options.resourcePacks())
                : gameData != null ? new File(gameData, "resource_packs") : null;
        File spDir = options != null && !options.skinPacks().isEmpty() ? new File(options.skinPacks())
                : gameData != null ? new File(gameData, "skin_packs") : null;
        File worldsDir = options != null && !options.worlds().isEmpty() ? new File(options.worlds())
                : gameData != null ? new File(gameData, plan.game().buildHint().isEmpty() ? "minecraftWorlds" : "worlds") : null;
        if (bpDir != null || rpDir != null || spDir != null || worldsDir != null) {
            Set<String> packIds = new HashSet<>();
            File[] packDirs = new File[] {bpDir, rpDir, spDir};
            Kind[] packKinds = new Kind[] {Kind.BEHAVIOR_PACK, Kind.RESOURCE_PACK, Kind.SKIN_PACK};
            for (int pi = 0; pi < packDirs.length; pi++) {
                File packs = packDirs[pi];
                if (packs == null) continue;
                Kind packKind = packKinds[pi];
                for (String folder : subdirs(packs)) {
                    File dir = new File(packs, folder);
                    String rel = relativePath(root, dir);
                    if (rel != null && (remoteDirs.contains(fold(rel)) || ownsBelow(localFiles, rel) || addonDirs.contains(fold(rel)))) continue;
                    BedrockHelper.Pack pack = readPack(dir);
                    if (pack == null || !packIds.add(pack.id)) continue;
                    ModpackItem it = new ModpackItem(pack.id, packKind, pack.name != null && !pack.name.trim().isEmpty() ? pack.name.trim()
                            : folder, pack.versionText(), dirSize(dir), null, dir);
                    it.archivePath = PACKS + pack.id + ".mcpack";
                    it.asset = "mcpack";
                    plan.items().add(it);
                }
            }
            plan.items().addAll(addons);
            if (worldsDir != null) {
                Set<String> used = new HashSet<>();
                for (String folder : subdirs(worldsDir)) {
                    File dir = new File(worldsDir, folder);
                    if (!new File(dir, "level.dat").isFile()) continue;
                    String name = levelName(dir);
                    boolean content = contentWorlds.contains(ContentPackages.slug(name.isEmpty() ? folder : name));
                    if (!content && ownedWorld(remotes.values(), folder, name)) continue; // its package installs it: a dependency
                    ModpackItem it = new ModpackItem(folder, Kind.WORLD, name.isEmpty() ? folder : name, folder, dirSize(dir), null, dir);
                    it.asset = "mcworld";
                    String base = folder.replaceAll("[*?\\[\\\\]", "_"), candidate = base;
                    for (int n = 2; !used.add(fold(candidate)); n++) candidate = base + " (" + n + ")";
                    it.archivePath = WORLDS + candidate + ".mcworld";
                    plan.items().add(it);
                }
            }
        } else {
            plan.items().addAll(addons);
        }
        return plan;
    }

    /** An archive path below {@code dir} for {@code name}, not yet used (folded): "name", "name (2)", ... */
    private static String unique(Set<String> used, String dir, String name, String ext) {
        String candidate = name;
        for (int n = 2; !used.add(fold(dir + candidate + ext)); n++) candidate = name + " (" + n + ")";
        return dir + candidate + ext;
    }

    /** The pack folders of installed files: the directories of their manifest.json files, none below another. */
    static List<String> packDirs(List<String> files) {
        List<String> dirs = BedrockHelper.dirsOf(files, BedrockHelper.MANIFEST);
        dirs.sort((x, y) -> BedrockHelper.depth(x) != BedrockHelper.depth(y) ? BedrockHelper.depth(x) - BedrockHelper.depth(y) : x.compareTo(y));
        List<String> out = new ArrayList<>();
        for (String d : dirs) {
            boolean below = d.isEmpty();
            for (String o : out) below |= d.startsWith(o + "/");
            if (!below) out.add(d);
        }
        return out;
    }

    /**
     * Whether a package other than content wrote the world in {@code folder} (level name {@code levelName}): one of its
     * mcworld assets names that folder (lip-workspace(7), "Bedrock content": the level name, else the asset's file
     * name). The game names the folders of the worlds it makes by itself otherwise.
     */
    public static boolean ownedWorld(Collection<Pkg> packages, String folder, String levelName) {
        for (Pkg p : packages) {
            if (ContentPackages.isContent(p.id)) continue;
            for (String src : p.worlds) if (BedrockHelper.worldName(levelName, src).equalsIgnoreCase(folder)) return true;
        }
        return false;
    }

    /**
     * The kind of an add-on by its packs: a behaviour pack when it has one, else a resource pack when it has one, else a
     * skin pack.
     */
    private static Kind addonKind(List<String> packDirs) {
        boolean resource = false, skin = false;
        for (String d : packDirs) {
            String path = ("/" + d + "/").toLowerCase(Locale.ROOT);
            if (path.contains("/behavior_packs/")) return Kind.BEHAVIOR_PACK;
            resource |= path.contains("/resource_packs/");
            skin |= path.contains("/skin_packs/");
        }
        return skin && !resource ? Kind.SKIN_PACK : Kind.RESOURCE_PACK;
    }

    private static void pin(ModpackPlan plan, List<ModpackDependency> deps, Set<String> pinned, Pkg p) {
        if (!pinned.add(fold(p.identity))) return;
        boolean loader = fold(p.id).equals(fold(LEVILAMINA_ID));
        deps.add(new ModpackDependency(p.identity, exactRange(p.version), loader));
        if (loader) {
            plan.leviLamina = exactRange(p.version);
        }
    }

    private static boolean isLoader(String identity) {
        int hash = identity.indexOf('#');
        return fold(hash < 0 ? identity : identity.substring(0, hash)).equals(fold(LEVILAMINA_ID));
    }

    /** The range that is exactly a version: the version without build metadata. */
    static String exactRange(String version) {
        int plus = version.indexOf('+');
        return plus < 0 ? version : version.substring(0, plus);
    }

    // #region Package file

    /**
     * The {@code lip.toml} of the export: format 4, the meta, and one entry of the default variant for (client,
     * {@code platform}), or (server, {@code platform}) when the build hint of the game is not "". Throws
     * IllegalArgumentException with lip's words when the meta makes no valid package file.
     */
    public static byte[] manifest(ModpackPlan plan, Collection<String> excluded, ModpackMeta meta, String platform) {
        List<ModpackItem> chosen = plan.chosen(excluded);
        StringBuilder b = new StringBuilder();
        b.append("format = 4\n");
        b.append("id = ").append(str(meta.id())).append('\n');
        b.append("version = ").append(str(meta.version())).append('\n');
        if (!meta.name().isEmpty() || !meta.description().isEmpty()) b.append("\n[info]\n");
        if (!meta.name().isEmpty()) b.append("name = ").append(str(meta.name())).append('\n');
        if (!meta.description().isEmpty()) b.append("description = ").append(str(meta.description())).append('\n');
        String hint = plan.game().buildHint();
        b.append("\n[[variants.\"\"]]\nside = ").append(hint.isEmpty() ? "\"client\"" : "\"server\"")
                .append("\nplatform = ").append(str(platform)).append('\n');
        List<String> configs = new ArrayList<>();
        boolean files = false;
        for (ModpackItem it : chosen) {
            if (it.kind() == Kind.CONFIG) configs.addAll(it.files);
            if (it.kind() == Kind.FILE) files |= !it.files.isEmpty();
        }
        Collections.sort(configs);
        if (!configs.isEmpty()) {
            b.append("preserve = [\n");
            for (String c : configs) b.append("    ").append(str(literalGlob(c))).append(",\n");
            b.append("]\n");
        }
        b.append("\n[variants.\"\".deps]\n");
        b.append(str(SourceChecks.MODPACK_KEY)).append(" = ").append(str(SourceChecks.MODPACK_VALUE)).append('\n');
        String gameKey = hint.isEmpty() ? SourceChecks.MINECRAFT : SourceChecks.MINECRAFT + "#" + hint;
        b.append(str(gameKey)).append(" = ").append(str(plan.game().release())).append('\n');
        for (ModpackDependency d : plan.chosenDependencies(excluded)) b.append(str(d.identity())).append(" = ").append(str(d.range())).append('\n');
        for (String type : new String[] {"mcmod", "mcpack", "mcaddon", "mcworld"}) {
            for (ModpackItem it : chosen) {
                if (!type.equals(it.asset)) continue;
                b.append("\n[[variants.\"\".assets]]\ntype = \"").append(type).append("\"\nsrc = ").append(str(it.archivePath)).append('\n');
            }
        }
        if (files || !configs.isEmpty()) {
            List<String> place = new ArrayList<>();
            if (files) place.add("{ src = \"" + FILES + "\", dest = \"\" }");
            if (!configs.isEmpty()) place.add("{ src = \"" + CONFIG + "\", dest = \"" + MODS + "/\" }");
            b.append("\n[[variants.\"\".assets]]\ntype = \"self\"\nplace = [").append(String.join(", ", place)).append("]\n");
        }
        byte[] data = b.toString().getBytes(StandardCharsets.UTF_8);
        try {
            PackageFile.parse(data);
        } catch (LipException e) {
            throw new IllegalArgumentException(e.getMessage(), e);
        }
        return data;
    }

    /** A TOML basic string of a template that renders to {@code s} ("{{" opens code in a package file). */
    public static String str(String s) {
        String t = s.replace("{{", "{{\"{{\"}}");
        StringBuilder b = new StringBuilder("\"");
        for (int i = 0; i < t.length(); i++) {
            char c = t.charAt(i);
            if (c == '"' || c == '\\') b.append('\\').append(c);
            else if (c < 0x20 || c == 0x7f) b.append(String.format(Locale.ROOT, "\\u%04X", (int) c));
            else b.append(c);
        }
        return b.append('"').toString();
    }

    /** A glob that matches only the path: '*', '?' and '[' each in brackets. */
    static String literalGlob(String path) {
        return path.replaceAll("([*?\\[])", "[$1]");
    }

    // #endregion

    // #region Writing

    /** Told the bytes read of the total. */
    public interface Progress {
        void onProgress(long done, long total);
    }

    /**
     * Writes the export of the files of {@code workspace} as a ZIP archive to {@code out}. {@code tmpDir} holds the
     * packs and worlds while they are compressed; {@code cancel} (null for none) is polled and makes it throw
     * InterruptedIOException.
     */
    public static void write(ModpackPlan plan, File workspace, Collection<String> excluded, ModpackMeta meta, OutputStream out,
            File tmpDir, Progress progress, Cancel cancel) throws IOException {
        List<ModpackItem> chosen = plan.chosen(excluded);
        byte[] manifest = manifest(plan, excluded, meta, plan.platform);
        long[] done = {0};
        long total = 0;
        for (ModpackItem it : chosen) total += it.size;
        Counter counter = new Counter(done, total, progress, cancel);
        ZipOutputStream zip = new ZipOutputStream(out);
        zip.putNextEntry(new ZipEntry("lip.toml"));
        zip.write(manifest);
        zip.closeEntry();
        Set<String> written = new HashSet<>();
        for (ModpackItem it : chosen) {
            if ("mcpack".equals(it.asset) || "mcworld".equals(it.asset)) {
                Map<String, Object> entries = new LinkedHashMap<>();
                for (String f : walk(it.dir)) entries.put(f, new File(it.dir, f));
                store(zip, it.archivePath, entries, tmpDir, counter);
            } else if ("mcaddon".equals(it.asset)) {
                Map<String, Object> entries = new LinkedHashMap<>();
                for (File dir : it.dirs) for (String f : walk(dir)) entries.put(dir.getName() + "/" + f, new File(dir, f));
                store(zip, it.archivePath, entries, tmpDir, counter);
            } else if ("mcmod".equals(it.asset)) {
                store(zip, it.archivePath, modEntries(workspace, it), tmpDir, counter);
            } else if (it.kind() == Kind.FILE) {
                for (String f : it.files) addFile(zip, FILES + f, new File(workspace, f), written, counter);
            } else if (it.kind() == Kind.CONFIG) {
                for (String f : it.files) addFile(zip, CONFIG + f.substring(MODS.length() + 1), new File(workspace, f), written, counter);
            }
        }
        zip.finish();
    }

    private static final class Counter {
        final long[] done;
        final long total;
        final Progress progress;
        final Cancel cancel;

        Counter(long[] done, long total, Progress progress, Cancel cancel) {
            this.done = done;
            this.total = total;
            this.progress = progress;
            this.cancel = cancel;
        }

        void copy(InputStream in, OutputStream out) throws IOException {
            byte[] buf = new byte[64 * 1024];
            for (int n; (n = in.read(buf)) > 0; ) {
                if (cancel != null && cancel.isCancelled()) throw new InterruptedIOException("cancelled");
                out.write(buf, 0, n);
                done[0] += n;
                if (progress != null) progress.onProgress(done[0], total);
            }
        }
    }

    private static void addFile(ZipOutputStream zip, String name, File file, Set<String> written, Counter counter) throws IOException {
        if (!written.add(fold(name))) return;
        zip.putNextEntry(new ZipEntry(name));
        try (InputStream in = new FileInputStream(file)) {
            counter.copy(in, zip);
        }
        zip.closeEntry();
    }

    /**
     * The files of the mcmod of a mod item: its files without configuration, at the root of the archive, with a
     * manifest.json whose "name" is the mod name its archive path gives (as the engine writes it to mods/&lt;name&gt;/).
     */
    private static Map<String, Object> modEntries(File root, ModpackItem it) throws IOException {
        String prefix = MODS + "/" + it.dir.getName() + "/";
        String name = it.archivePath.substring(MOD_ASSETS.length(), it.archivePath.length() - ".mcmod".length());
        Map<String, Object> entries = new LinkedHashMap<>();
        File manifest = new File(it.dir, BedrockHelper.MANIFEST);
        com.google.gson.JsonObject m = manifest.isFile() ? BedrockHelper.lenientObject(Files.readAllBytes(manifest.toPath())) : null;
        boolean keep = m != null && m.has("name") && m.get("name").isJsonPrimitive() && name.equals(m.get("name").getAsString());
        for (String f : it.files) {
            String rel = f.substring(prefix.length());
            if (!keep && rel.equals(BedrockHelper.MANIFEST)) continue;
            entries.put(rel, new File(root, f));
        }
        if (!keep) {
            if (m == null) m = new com.google.gson.JsonObject();
            m.addProperty("name", name);
            entries.put(BedrockHelper.MANIFEST, new com.google.gson.GsonBuilder().setPrettyPrinting().disableHtmlEscaping().create()
                    .toJson(m).getBytes(StandardCharsets.UTF_8));
        }
        return entries;
    }

    /**
     * Writes entries (archive path to a File or the bytes) as a ZIP archive, stored (it is compressed already) as the
     * entry name.
     */
    private static void store(ZipOutputStream zip, String name, Map<String, Object> entries, File tmpDir, Counter counter) throws IOException {
        File tmp = File.createTempFile("modpack-", ".zip", tmpDir);
        try {
            try (ZipOutputStream inner = new ZipOutputStream(new FileOutputStream(tmp))) {
                for (Map.Entry<String, Object> e : entries.entrySet()) {
                    inner.putNextEntry(new ZipEntry(e.getKey()));
                    try (InputStream in = e.getValue() instanceof File ? new FileInputStream((File) e.getValue())
                            : new java.io.ByteArrayInputStream((byte[]) e.getValue())) {
                        counter.copy(in, inner);
                    }
                    inner.closeEntry();
                }
            }
            CRC32 crc = new CRC32();
            byte[] buf = new byte[64 * 1024];
            try (InputStream in = new FileInputStream(tmp)) {
                for (int n; (n = in.read(buf)) > 0; ) crc.update(buf, 0, n);
            }
            ZipEntry e = new ZipEntry(name);
            e.setMethod(ZipEntry.STORED);
            e.setSize(tmp.length());
            e.setCompressedSize(tmp.length());
            e.setCrc(crc.getValue());
            zip.putNextEntry(e);
            try (InputStream in = new FileInputStream(tmp)) {
                for (int n; (n = in.read(buf)) > 0; ) zip.write(buf, 0, n);
            }
            zip.closeEntry();
        } finally {
            tmp.delete();
        }
    }

    // #endregion

    // #region Mod configuration (LiteLDev/lip#511)

    /**
     * The configuration files of a mod directory, relative to it: the JSON and TOML files below {@code config/}, then
     * {@code config.json} and {@code config.toml}. Other files, e.g. {@code data/config.json}, are not configuration.
     */
    public static List<String> modConfigFiles(File modDir) {
        List<String> out = new ArrayList<>();
        File config = new File(modDir, "config");
        if (config.isDirectory() && !Files.isSymbolicLink(config.toPath())) {
            for (String f : walk(config)) if (isConfigName(f)) out.add("config/" + f);
        }
        for (String name : new String[] {"config.json", "config.toml"}) {
            File f = new File(modDir, name);
            if (f.isFile() && !Files.isSymbolicLink(f.toPath())) out.add(name);
        }
        return out;
    }

    /** Whether a workspace-relative path is mod configuration: mods/&lt;m&gt;/config/**&#47;*.{json,toml} or mods/&lt;m&gt;/config.{json,toml}. */
    public static boolean isConfigPath(String rel) {
        String[] s = rel.split("/");
        if (s.length < 3 || !s[0].equals(MODS)) return false;
        if (s.length == 3) return s[2].equals("config.json") || s[2].equals("config.toml");
        return s[2].equals("config") && isConfigName(s[s.length - 1]);
    }

    private static boolean isConfigName(String name) {
        String n = name.toLowerCase(Locale.ROOT);
        return n.endsWith(".json") || n.endsWith(".toml");
    }

    // #endregion

    // #region Files

    static String fold(String s) {
        return s.toLowerCase(Locale.ROOT);
    }

    /** The directories above a path ("a", "a/b" for "a/b/c"). */
    private static List<String> parents(String path) {
        List<String> out = new ArrayList<>();
        for (int i = path.indexOf('/'); i >= 0; i = path.indexOf('/', i + 1)) out.add(path.substring(0, i));
        return out;
    }

    private static Set<String> lower(List<String> files) {
        Set<String> out = new HashSet<>();
        for (String f : files) out.add(fold(f));
        return out;
    }

    private static boolean ownsBelow(Set<String> folded, String dir) {
        String prefix = fold(dir) + "/";
        for (String f : folded) if (f.startsWith(prefix)) return true;
        return false;
    }

    /**
     * The path of {@code f} relative to the workspace {@code root}, '/'-separated: below it, or (a shared
     * games/com.mojang) beside it with leading ".." segments; "" for the root itself, null when there is none.
     */
    public static String relativePath(File root, File f) {
        try {
            java.nio.file.Path r = root.getAbsoluteFile().toPath().normalize(), p = f.getAbsoluteFile().toPath().normalize();
            if (r.getRoot() == null || !r.getRoot().equals(p.getRoot())) return null;
            return r.relativize(p).toString().replace(File.separatorChar, '/');
        } catch (IllegalArgumentException e) {
            return null;
        }

    }

    static String relative(File root, File f) {
        String r = root.getAbsolutePath(), p = f.getAbsolutePath();
        if (!p.startsWith(r + File.separator)) return null;
        return p.substring(r.length() + 1).replace(File.separatorChar, '/');
    }

    private static List<String> subdirs(File dir) {
        String[] names = dir.list();
        if (names == null) return Collections.emptyList();
        List<String> out = new ArrayList<>();
        for (String n : names) {
            File f = new File(dir, n);
            if (f.isDirectory() && !Files.isSymbolicLink(f.toPath())) out.add(n);
        }
        Collections.sort(out);
        return out;
    }

    /** The regular files below dir, relative to it, '/'-separated, sorted; links are skipped. */
    public static List<String> walk(File dir) {
        List<String> out = new ArrayList<>();
        walk(dir, "", out);
        return out;
    }

    private static void walk(File dir, String prefix, List<String> out) {
        String[] names = dir.list();
        if (names == null) return;
        Arrays.sort(names);
        for (String n : names) {
            File f = new File(dir, n);
            if (Files.isSymbolicLink(f.toPath())) continue;
            if (f.isDirectory()) walk(f, prefix + n + "/", out);
            else if (f.isFile()) out.add(prefix + n);
        }
    }

    private static long dirSize(File dir) {
        long n = 0;
        for (String f : walk(dir)) n += new File(dir, f).length();
        return n;
    }

    private static BedrockHelper.Pack readPack(File dir) {
        File m = new File(dir, "manifest.json");
        if (!m.isFile()) return null;
        try {
            return BedrockHelper.pack(Files.readAllBytes(m.toPath()), "");
        } catch (IOException e) {
            return null;
        }

    }

    private static String modVersion(File dir) {
        try {
            com.google.gson.JsonObject o = BedrockHelper.lenientObject(Files.readAllBytes(new File(dir, "manifest.json").toPath()));
            return o != null && o.has("version") && o.get("version").isJsonPrimitive() ? o.get("version").getAsString() : "";
        } catch (IOException e) {
            return "";
        }
    }

    private static String levelName(File dir) {
        File f = new File(dir, "levelname.txt");
        if (!f.isFile()) return "";
        try (BufferedReader r = new BufferedReader(new InputStreamReader(new FileInputStream(f), StandardCharsets.UTF_8))) {
            String line = r.readLine();
            if (line == null) return "";
            return (line.startsWith("﻿") ? line.substring(1) : line).trim();
        } catch (IOException e) {
            return "";
        }
    }

    // #endregion
}

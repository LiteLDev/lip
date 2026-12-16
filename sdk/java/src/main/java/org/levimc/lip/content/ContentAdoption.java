package org.levimc.lip.content;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.levimc.lip.engine.Bedrock;
import org.levimc.lip.engine.BedrockLayout;
import org.levimc.lip.host.Reporter;
import org.levimc.lip.engine.Engine;
import org.levimc.lip.engine.InstalledPackage;
import org.levimc.lip.modpack.ModpackExport;

import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.OutputStream;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Collections;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;
import java.util.regex.Pattern;

/**
 * Adoption (lip-workspace(7), "Adoption"): the mods, packs and worlds of an instance that no package owns, placed by
 * hand or by an earlier launcher, become the content packages ({@code levimc.internal/...}) they are, recorded in the
 * state without changing any file of the instance; their archives are kept in the local store so that they can be
 * installed again. Content whose identity cannot be read is left alone, and each failure is logged and skipped.
 */
public final class ContentAdoption {
    private static final Pattern MOD_NAME = Pattern.compile("[A-Za-z0-9][A-Za-z0-9._-]*");

    private ContentAdoption() {
    }

    /**
     * The content of {@code workspace} that no package of {@code state} owns, each landed as its content package in
     * the local store of {@code workspace} for {@code platform}: mod folders whose manifest.json names them, the packs of
     * the layout (one per pack id), and its worlds that no package wrote.
     */
    public static List<Engine.Adoption> scan(File workspace, BedrockLayout layout, Engine.State state,
                                                    String platform, Reporter log) {
        Set<String> owned = new HashSet<>(), identities = new HashSet<>();
        List<ModpackExport.Pkg> pkgs = ModpackExport.Pkg.of(state.packages());
        for (InstalledPackage p : state.packages()) {
            identities.add(key(p.id()));
            for (String f : p.files()) owned.add(key(f));
        }
        List<Engine.Adoption> out = new ArrayList<>();

        File mods = new File(workspace, "mods");
        for (String folder : subdirs(mods)) {
            File dir = new File(mods, folder);
            String rel = "mods/" + folder;
            List<String> files = prefixed(rel, ModpackExport.walk(dir));
            if (files.isEmpty() || anyOwned(owned, files) || !MOD_NAME.matcher(folder).matches()) continue;
            JsonObject manifest = json(new File(dir, Bedrock.MANIFEST));
            JsonElement name = manifest == null ? null : manifest.get("name");
            if (name == null || !name.isJsonPrimitive() || !folder.equals(name.getAsString())) continue; // no identity
            if (identities.contains(key(ContentPackages.INTERNAL + "mcmod/" + folder))) continue;
            try {
                out.add(new Engine.Adoption(ContentPackages.landMod(workspace, dir, folder, state.side(), platform).source, files));
            } catch (IOException | RuntimeException e) {
                log.warning("Not adopting the mod " + folder + ": " + e.getMessage());
            }
        }

        if (layout == null || layout.unavailable() != null) return out;
        Map<String, List<File>> packs = new LinkedHashMap<>();
        Map<String, List<String>> packFiles = new LinkedHashMap<>();
        for (String kind : new String[] {layout.behaviorPacks(), layout.resourcePacks(), layout.skinPacks()}) {
            if (kind == null) continue;
            for (String folder : subdirs(new File(workspace, kind))) {
                File dir = new File(new File(workspace, kind), folder);
                List<String> files = prefixed(kind + "/" + folder, ModpackExport.walk(dir));
                if (files.isEmpty() || anyOwned(owned, files)) continue;
                Bedrock.Pack pack;
                try {
                    File m = new File(dir, Bedrock.MANIFEST);
                    pack = m.isFile() ? Bedrock.pack(Files.readAllBytes(m.toPath()), "") : null;
                } catch (IOException e) {
                    pack = null;
                }
                if (pack == null || identities.contains(key(ContentPackages.INTERNAL + "mcpack/" + pack.id))) continue;
                packs.computeIfAbsent(pack.id, k -> new ArrayList<>()).add(dir);
                packFiles.computeIfAbsent(pack.id, k -> new ArrayList<>()).addAll(files);
            }
        }
        for (Map.Entry<String, List<File>> p : packs.entrySet()) {
            try {
                File dir = p.getValue().get(0);
                File copy = zipped(workspace, dir, dir.getName() + ".mcpack");
                try {
                    // The content is the directory: its name names the content file (lip-package(7), "Content packages").
                    out.add(new Engine.Adoption(ContentPackages.land(workspace, copy, dir.getName() + ".mcpack", state.side(),
                            platform).source, packFiles.get(p.getKey())));
                } finally {
                    discard(copy);
                }
            } catch (IOException | RuntimeException e) {
                log.warning("Not adopting the pack " + p.getKey() + ": " + e.getMessage());
            }
        }

        Set<String> slugs = new HashSet<>();
        File worlds = new File(workspace, layout.worlds());
        for (String folder : subdirs(worlds)) {
            File dir = new File(worlds, folder);
            if (!new File(dir, Bedrock.LEVEL_DAT).isFile()) continue;
            String levelName = levelName(dir);
            if (ModpackExport.ownedWorld(pkgs, folder, levelName)) continue; // a package wrote it
            String slug = ContentPackages.slug(levelName.isEmpty() ? folder : levelName);
            if (!slugs.add(slug) || identities.contains(key(ContentPackages.INTERNAL + "mcworld/" + slug))) continue;
            try {
                File copy = zipped(workspace, dir, (levelName.isEmpty() ? folder : levelName) + ".mcworld");
                try {
                    // A world is never owned (lip-workspace(7)): the package records no files.
                    out.add(new Engine.Adoption(ContentPackages.land(workspace, copy, folder + ".mcworld", state.side(),
                            platform).source, Collections.<String>emptyList()));
                } finally {
                    discard(copy);
                }
            } catch (IOException | RuntimeException e) {
                log.warning("Not adopting the world " + folder + ": " + e.getMessage());
            }
        }
        return out;
    }

    /**
     * A temporary ZIP archive of a folder, named {@code name} (its file name), in a folder of its own below the local
     * store of the workspace; {@link #discard} deletes it.
     */
    private static File zipped(File workspace, File dir, String name) throws IOException {
        File tmpDir = new File(LocalSources.localDir(workspace), ".tmp-" + java.util.UUID.randomUUID());
        if (!tmpDir.isDirectory() && !tmpDir.mkdirs()) throw new IOException("cannot create " + tmpDir);
        File tmp = new File(tmpDir, LocalSources.sanitize(name).isEmpty() ? "content.zip" : LocalSources.sanitize(name));
        try (OutputStream out = new FileOutputStream(tmp)) {
            ContentPackages.zipFolder(dir, out, null);
        }
        return tmp;
    }

    private static void discard(File zipped) {
        org.levimc.lip.engine.Config.delete(zipped.getParentFile());
    }

    private static List<String> prefixed(String dir, List<String> files) {
        List<String> out = new ArrayList<>();
        for (String f : files) out.add(dir + "/" + f);
        return out;
    }

    private static boolean anyOwned(Set<String> owned, List<String> files) {
        for (String f : files) if (owned.contains(key(f))) return true;
        return false;
    }

    private static JsonObject json(File f) {
        try {
            return f.isFile() ? Bedrock.lenientObject(Files.readAllBytes(f.toPath())) : null;
        } catch (IOException e) {
            return null;
        }
    }

    private static String levelName(File dir) {
        File f = new File(dir, Bedrock.LEVEL_NAME);
        if (!f.isFile()) return "";
        try (java.io.InputStream in = new java.io.FileInputStream(f)) {
            return Bedrock.firstLine(in).trim();
        } catch (IOException e) {
            return "";
        }
    }

    private static List<String> subdirs(File dir) {
        String[] names = dir.list();
        if (names == null) return Collections.emptyList();
        List<String> out = new ArrayList<>();
        for (String n : names) {
            File f = new File(dir, n);
            if (f.isDirectory() && !Files.isSymbolicLink(f.toPath()) && !n.startsWith(".")) out.add(n);
        }
        Collections.sort(out);
        return out;
    }

    private static String key(String s) {
        return s.toLowerCase(Locale.ROOT);
    }
}

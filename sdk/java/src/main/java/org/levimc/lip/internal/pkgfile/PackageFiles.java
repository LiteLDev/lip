package org.levimc.lip.internal.pkgfile;

import com.google.gson.JsonArray;
import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.levimc.lip.Asker;
import org.levimc.lip.internal.SourceChecks;
import org.levimc.lip.internal.toml.TextFormats;
import org.levimc.lip.internal.toml.TomlJson;

import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.FileAlreadyExistsException;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.List;

/** Creates the package file of a package repository: lip pkg init and lip pkg migrate (protocol/lip-pkg.1.scd). */
final class PackageFiles {
    private PackageFiles() {
    }

    /** The version that {@link #init} writes. */
    static final String INITIAL_VERSION = "0.1.0";

    /** The side of the entry that {@link #init} writes. */
    static final String INITIAL_SIDE = "server";

    /** The platform of the entry that {@link #init} writes. */
    static final String INITIAL_PLATFORM = "win-x64";

    /**
     * The package file that lip pkg init writes for a package id: exactly the members of
     * {@code { "format": 4, "id": "<id>", "version": "0.1.0", "variants": { "": [ { "side": "server",
     * "platform": "win-x64" } ] } }}.
     */
    static JsonObject initial(String id) {
        JsonObject entry = new JsonObject();
        entry.addProperty("side", INITIAL_SIDE);
        entry.addProperty("platform", INITIAL_PLATFORM);
        JsonArray entries = new JsonArray();
        entries.add(entry);
        JsonObject variants = new JsonObject();
        variants.add("", entries);
        JsonObject document = new JsonObject();
        document.addProperty(PackageFileParser.FORMAT_KEY, PackageFileParser.FORMAT);
        document.addProperty("id", id);
        document.addProperty("version", INITIAL_VERSION);
        document.add("variants", variants);
        return document;
    }

    /** Why a string is not a package id (protocol/lip-package.7.scd, "Package ids"); null when it is one. */
    static String checkId(String id) {
        return SourceChecks.checkModulePath(id);
    }

    /**
     * lip pkg init (protocol/lip-pkg.1.scd, "lip pkg init"): writes {@code lip.toml} in a directory with
     * {@link #initial} of the package id, which the caller asked the user for ({@link #checkId}). Throws
     * {@link PackageFileException} when the id is not a package id or when {@code lip.toml} exists, which it does not
     * replace, and {@link IOException} when it cannot be written.
     */
    static void init(File directory, String id) throws PackageFileException, IOException {
        String reason = checkId(id);
        if (reason != null) throw new PackageFileException("'" + id + "' is not a package id: " + reason);
        File path = new File(directory, PackageFileParser.FILE_NAME);
        if (path.isDirectory()) {
            throw new PackageFileException("A directory named " + PackageFileParser.FILE_NAME + " exists in "
                    + directory + ", so lip pkg init cannot write " + PackageFileParser.FILE_NAME + " there. Move or"
                    + " rename that directory and run 'lip pkg init' again.");
        }
        if (path.exists()) {
            throw new PackageFileException(PackageFileParser.FILE_NAME + " already exists in " + directory + ", and"
                    + " lip pkg init does not replace it. To edit the package, change " + PackageFileParser.FILE_NAME
                    + " by hand; to start over, delete " + PackageFileParser.FILE_NAME + " and run 'lip pkg init'"
                    + " again.");
        }
        byte[] bytes = TomlJson.serializeToUtf8Bytes(initial(id));
        OutputStream out;
        try {
            out = Files.newOutputStream(path.toPath(), java.nio.file.StandardOpenOption.CREATE_NEW,
                    java.nio.file.StandardOpenOption.WRITE);
        } catch (FileAlreadyExistsException e) {
            throw new PackageFileException(PackageFileParser.FILE_NAME + " was created in " + directory + " by another"
                    + " program meanwhile, and lip pkg init does not replace it. Delete " + PackageFileParser.FILE_NAME
                    + " and run 'lip pkg init' again to start over.", e);
        }
        // The file was created here: one that cannot be written whole is not left behind.
        try (OutputStream o = out) {
            o.write(bytes);
        } catch (IOException e) {
            Files.deleteIfExists(path.toPath());
            throw e;
        }
    }

    /**
     * lip pkg migrate (protocol/lip-compatibility.7.scd, "lip pkg migrate"): writes atomically, as {@code lip.toml} in a
     * directory, a package file migrated from the {@code tooth.json} there, then deletes {@code tooth.json}. Values
     * the result needs are asked for through the asker before anything is written. Returns notes on what was dropped
     * or converted with another meaning, each naming the field it comes from.
     * <p>
     * Throws {@link PackageFileException}, having changed nothing, when {@code lip.toml} exists, {@code tooth.json} is
     * missing or is not one that protocol/lip-compatibility.7.scd, "tooth.json" reads, the user cannot be asked, or the
     * result would not be a valid package file; and {@link IOException} when a file cannot be read, written or
     * deleted.
     */
    static List<String> migrate(File directory, Asker asker, org.levimc.lip.Cancel cancel)
            throws PackageFileException, IOException, org.levimc.lip.LipException {
        File packageFile = new File(directory, PackageFileParser.FILE_NAME);
        File toothFile = new File(directory, ToothCompat.FILE_NAME);
        if (packageFile.exists()) {
            throw new PackageFileException(packageFile + " already exists, so this package repository already uses "
                    + PackageFileParser.FILE_NAME + ": there is nothing to migrate.");
        }
        if (!toothFile.isFile()) {
            throw new PackageFileException("There is no " + ToothCompat.FILE_NAME + " in " + directory + ". Run 'lip"
                    + " pkg migrate' in the root directory of the package repository, the one that holds "
                    + ToothCompat.FILE_NAME + ".");
        }

        JsonObject root, tooth;
        ToothMigrator.Result result;
        try {
            JsonElement parsed = TextFormats.parseJson(Files.readAllBytes(toothFile.toPath()));
            if (!parsed.isJsonObject()) throw new IllegalArgumentException("The file is not a JSON object.");
            root = parsed.getAsJsonObject();
            tooth = ToothCompat.format3(root.deepCopy());
            result = ToothMigrator.migrate(tooth, asker);
        } catch (IllegalArgumentException e) {
            throw new PackageFileException("Cannot read " + ToothCompat.FILE_NAME + " in " + directory + ", so it cannot"
                    + " be migrated; nothing was changed. Fix the problem below, then run 'lip pkg migrate' again: "
                    + e.getMessage(), e, true);
        }
        List<String> notes = new ArrayList<>(result.notes);
        notes.addAll(ToothMigrator.droppedFields(root, tooth));

        byte[] bytes;
        try {
            bytes = TomlJson.serializeToUtf8Bytes(ToothTemplates.restore(result.document, root));
            PackageFileParser.parseToml(bytes);
        } catch (IllegalArgumentException e) {
            throw new PackageFileException("Cannot migrate " + ToothCompat.FILE_NAME + " in " + directory + ": the"
                    + " converted file would not be a valid " + PackageFileParser.FILE_NAME + ", so nothing was"
                    + " changed. The value named below is a path in the converted " + PackageFileParser.FILE_NAME
                    + ", not in your " + ToothCompat.FILE_NAME + ": find the value it was converted from among the"
                    + " variants and placements of your file, fix it, and run 'lip pkg migrate' again. "
                    + e.getMessage(), e, true);
        }
        PackageFileOperations.check(cancel);

        // Written atomically (protocol/lip-protocol.7.scd): a lip.toml created meanwhile is not replaced, and tooth.json is
        // deleted only once lip.toml is in place.
        File temporary = new File(packageFile.getPath() + ".tmp");
        try {
            try (FileOutputStream out = new FileOutputStream(temporary)) {
                out.write(bytes);
                out.getFD().sync();
            }
            Files.move(temporary.toPath(), packageFile.toPath());
        } catch (FileAlreadyExistsException e) {
            throw new PackageFileException(PackageFileParser.FILE_NAME + " was created in " + directory + " by another"
                    + " program meanwhile; " + ToothCompat.FILE_NAME + " was not changed.", e);
        } catch (IOException e) {
            throw new IOException("Cannot write the migrated " + PackageFileParser.FILE_NAME + " to " + packageFile
                    + "; " + ToothCompat.FILE_NAME + " was not changed.", e);
        } finally {
            Files.deleteIfExists(temporary.toPath());
        }

        try {
            if (!toothFile.canWrite()) toothFile.setWritable(true);
            Files.delete(toothFile.toPath());
        } catch (IOException e) {
            throw new IOException("Wrote " + packageFile + ", but cannot delete " + toothFile + ". Delete "
                    + ToothCompat.FILE_NAME + " yourself: lip reads " + PackageFileParser.FILE_NAME + " and ignores "
                    + ToothCompat.FILE_NAME + " next to it.", e);
        }
        return notes;
    }

    /** The text of a migrated package file, for tests: {@link #migrate} without the files. */
    static String migrateText(byte[] toothJson, Asker asker) throws PackageFileException {
        JsonObject root = TextFormats.parseJson(toothJson).getAsJsonObject();
        JsonObject tooth = ToothCompat.format3(root.deepCopy());
        ToothMigrator.Result result = ToothMigrator.migrate(tooth, asker);
        return new String(TomlJson.serializeToUtf8Bytes(ToothTemplates.restore(result.document, root)),
                StandardCharsets.UTF_8);
    }
}

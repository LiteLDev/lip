package org.levimc.lip.packagefile;

import org.levimc.lip.internal.pkgfile.*;

import com.google.gson.JsonObject;

import org.levimc.lip.internal.toml.TomlFormatException;
import org.levimc.lip.internal.toml.TomlJson;
import org.levimc.lip.internal.toml.TomlPatcher;

import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.nio.ByteBuffer;
import java.nio.charset.CharacterCodingException;
import java.nio.charset.CodingErrorAction;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.StandardCopyOption;

/** Reads and writes the {@code lip.toml} of a directory for the editor. */
final class PackageFileStore {
    private PackageFileStore() {
    }

    private static final byte[] BOM = {(byte) 0xEF, (byte) 0xBB, (byte) 0xBF};

    /**
     * Reads the {@code lip.toml} of a directory; one that does not exist has no text. Throws
     * {@link TomlFormatException} when it is not a TOML file that represents a JSON object, and {@link IOException}
     * when it cannot be read.
     */
    public static PackageFileText read(File directory) throws IOException {
        File path = new File(directory, PackageFileParser.FILE_NAME);
        if (!path.isFile()) return new PackageFileText(path, null, null, false);
        byte[] bytes = Files.readAllBytes(path.toPath());
        boolean bom = bytes.length >= 3 && bytes[0] == BOM[0] && bytes[1] == BOM[1] && bytes[2] == BOM[2];
        String text;
        try {
            text = StandardCharsets.UTF_8.newDecoder().onMalformedInput(CodingErrorAction.REPORT)
                    .onUnmappableCharacter(CodingErrorAction.REPORT)
                    .decode(ByteBuffer.wrap(bytes, bom ? 3 : 0, bytes.length - (bom ? 3 : 0))).toString();
        } catch (CharacterCodingException e) {
            throw new TomlFormatException("The file is not valid UTF-8 text. Save it with the UTF-8 encoding.", e);
        }
        return new PackageFileText(path, text, TomlJson.parse(text), bom);
    }

    /**
     * The text to write for a draft: for a file that exists, its text changed as little as it can be, or written whole
     * when it cannot be; otherwise written whole ({@link TomlJson#serialize}).
     */
    public static PackageFileUpdate update(PackageFileText file, PackageDraft draft) {
        JsonObject updated = draft.toJson(file.written);
        if (file.text != null && file.written != null) {
            if (file.written.equals(updated)) return new PackageFileUpdate(file.text, true, false);
            String patched = TomlPatcher.patch(file.text, file.written, updated);
            if (patched != null) return new PackageFileUpdate(patched, true, true);
        }
        return new PackageFileUpdate(TomlJson.serialize(updated), !file.exists(), true);
    }

    /** Whether the file is still as it was read: false when it was changed, created or deleted since. */
    public static boolean unchanged(PackageFileText file) {
        if (!file.path.isFile()) return !file.exists();
        if (!file.exists()) return false;
        try {
            PackageFileText now = read(file.path.getParentFile());
            return file.text.equals(now.text) && now.bom == file.bom;
        } catch (IOException | IllegalArgumentException e) {
            return false;
        }
    }

    /**
     * Writes the text to the file atomically (prot/lip-protocol.7.scd, "Files"): to {@code lip.toml.tmp} next to it,
     * which then replaces it. A byte order mark that the file had is kept.
     */
    public static void write(PackageFileText file, String text) throws IOException {
        File temporary = new File(file.path.getPath() + ".tmp");
        byte[] bytes = text.getBytes(StandardCharsets.UTF_8);
        try {
            try (FileOutputStream out = new FileOutputStream(temporary)) {
                if (file.bom) out.write(BOM);
                out.write(bytes);
                out.getFD().sync();
            }
            Files.move(temporary.toPath(), file.path.toPath(), StandardCopyOption.REPLACE_EXISTING,
                    StandardCopyOption.ATOMIC_MOVE);
        } catch (IOException e) {
            // The renaming failed already; that is what the caller hears of.
            Files.deleteIfExists(temporary.toPath());
            throw e;
        }
    }
}

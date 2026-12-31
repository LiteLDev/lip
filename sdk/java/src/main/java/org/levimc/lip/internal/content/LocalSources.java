package org.levimc.lip.internal.content;

import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.StandardCopyOption;
import java.security.DigestOutputStream;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.List;
import java.util.UUID;
import java.util.zip.ZipEntry;
import java.util.zip.ZipOutputStream;

import okio.ByteString;

/**
 * The local store of a workspace ({@code <workspace>/.lip/local}, protocol/lip-workspace.7.scd "Content packages"): copies
 * of the archives and folders the user picked, each a ZIP archive in the file {@code .lip/local/<h>}, {@code <h>} the
 * SHA-256 of its content in lowercase hexadecimal, so that the same content always has the same path and can be
 * installed again. An operation of the engine deletes the files of the store that its state file does not record.
 * The legacy store of a data directory ({@code <data>/local/<12 hexadecimal digits>/}) is copied into it as the engine
 * reads its sources ({@link #migrate}). Where a copy comes from is a {@link Node} (a folder or file, or a document of a
 * storage provider that the program reads, such as the Storage Access Framework of Android) or an {@link Opener} of an archive.
 */
public final class LocalSources {
    /** The path of the store below the workspace. */
    public static final String DIR_NAME = ".lip/local";
    /** The digits of the name of a file of the store: a whole SHA-256. */
    public static final int HASH_DIGITS = 64;
    /** The digits of the name of a folder of the legacy store of a data directory. */
    static final int LEGACY_HASH_DIGITS = 12;
    public static final int MAX_DEPTH = 32;
    private static final int MAX_NAME_LENGTH = 80;

    private LocalSources() {
    }

    @FunctionalInterface
    public interface Opener {
        InputStream open() throws IOException;
    }

    public interface Node {
        String name();

        boolean isDirectory();

        List<Node> children() throws IOException;

        InputStream open() throws IOException;
    }

    /** A local folder or file as a {@link Node} (links are left out). */
    public static Node fileNode(File f) {
        return new Node() {
            @Override
            public String name() {
                return f.getName();
            }

            @Override
            public boolean isDirectory() {
                return f.isDirectory();
            }

            @Override
            public List<Node> children() throws IOException {
                String[] names = f.list();
                if (names == null) throw new IOException("cannot list " + f);
                List<Node> out = new ArrayList<>();
                for (String n : names) {
                    File c = new File(f, n);
                    if (!Files.isSymbolicLink(c.toPath())) out.add(fileNode(c));
                }
                return out;
            }

            @Override
            public InputStream open() throws IOException {
                return new java.io.FileInputStream(f);
            }
        };
    }

    /** The local store of {@code workspace}. */
    public static File localDir(File workspace) {
        return new File(workspace, DIR_NAME);
    }

    /**
     * Where the local source {@code path} is in the store of {@code workspace}: a file or folder of the legacy store of
     * a data directory ({@code <data>/local/<12 hexadecimal digits>/<name>}) is copied into it (and left where it was);
     * any other path is returned as it is.
     */
    public static File migrate(File workspace, File path) throws IOException {
        File hashDir = path.getParentFile(), store = hashDir == null ? null : hashDir.getParentFile();
        if (store == null || !store.getName().equals("local") || !hashDir.getName().matches("[0-9a-f]{" + LEGACY_HASH_DIGITS + "}")
                || !path.exists()) {
            return path;
        }
        if (path.isDirectory()) return importDirectory(workspace, fileNode(path));
        return importArchive(workspace, path.getName(), () -> new java.io.FileInputStream(path));
    }

    /**
     * Copies an archive into the store of {@code workspace} as the file {@code .lip/local/<h>}, {@code <h>} the SHA-256
     * of its content (protocol/lip-workspace.7.scd, "Content packages"); returns that file. {@code displayName} names the
     * archive in messages only.
     */
    public static File importArchive(File workspace, String displayName, Opener opener) throws IOException {
        File base = localDir(workspace);
        if (!base.isDirectory() && !base.mkdirs() && !base.isDirectory()) throw new IOException("cannot create " + base);
        File tmp = new File(base, ".tmp-" + UUID.randomUUID());
        try {
            MessageDigest digest = sha256();
            try (InputStream in = opener.open(); OutputStream out = new FileOutputStream(tmp)) {
                if (in == null) throw new IOException("cannot open " + displayName);
                copy(in, out, digest);
            }
            return store(base, tmp, hex(digest.digest()));
        } finally {
            Files.deleteIfExists(tmp.toPath());
        }
    }

    /**
     * Copies a folder into the store of {@code workspace} as a ZIP archive of its files ({@link #importArchive}), written
     * the same way for the same files, so the same folder always lands at the same path; returns that file.
     */
    public static File importDirectory(File workspace, Node folder) throws IOException {
        if (!folder.isDirectory()) {
            throw new IOException(folder.name() + " is not a folder");
        }
        File base = localDir(workspace);
        if (!base.isDirectory() && !base.mkdirs() && !base.isDirectory()) throw new IOException("cannot create " + base);
        File tmp = new File(base, ".tmp-" + UUID.randomUUID());
        try {
            MessageDigest digest = sha256();
            try (OutputStream out = new DigestOutputStream(new FileOutputStream(tmp), digest);
                 ZipOutputStream zip = new ZipOutputStream(out)) {
                zipTree(folder, zip, "", 0);
                zip.finish();
            }
            return store(base, tmp, hex(digest.digest()));
        } finally {
            Files.deleteIfExists(tmp.toPath());
        }
    }

    /** Moves {@code tmp} to {@code base/<h>} unless that file exists; returns it. */
    private static File store(File base, File tmp, String h) throws IOException {
        File dest = new File(base, h);
        if (!dest.isFile()) {
            try {
                Files.move(tmp.toPath(), dest.toPath(), StandardCopyOption.REPLACE_EXISTING);
            } catch (IOException e) {
                if (!dest.isFile()) throw e; // another import of the same content was first
            }
        }
        return dest;
    }

    /**
     * Writes a deterministic ZIP archive containing the given relative entry paths and byte payloads to
     * {@code <workspace>/.lip/local/<sha256>} and returns that file.
     */
    public static File importEntries(File workspace, java.util.Map<String, byte[]> entries) throws IOException {
        java.util.Map<String, Opener> openers = new java.util.LinkedHashMap<>();
        for (java.util.Map.Entry<String, byte[]> e : entries.entrySet()) openers.put(e.getKey(), bytes(e.getValue()));
        return importStreams(workspace, openers);
    }

    /** An opener of {@code data}. */
    public static Opener bytes(byte[] data) {
        return () -> new java.io.ByteArrayInputStream(data == null ? new byte[0] : data);
    }

    /** As {@link #importEntries}, copying each entry from its stream to the file. */
    public static File importStreams(File workspace, java.util.Map<String, Opener> entries) throws IOException {
        File base = localDir(workspace);
        if (!base.isDirectory() && !base.mkdirs() && !base.isDirectory()) throw new IOException("cannot create " + base);
        File tmp = new File(base, ".tmp-" + UUID.randomUUID());
        try {
            MessageDigest digest = sha256();
            List<String> keys = new ArrayList<>(entries.keySet());
            java.util.Collections.sort(keys);
            try (OutputStream out = new DigestOutputStream(new java.io.BufferedOutputStream(new FileOutputStream(tmp), 65536), digest);
                 ZipOutputStream zip = new ZipOutputStream(out)) {
                byte[] buf = new byte[65536];
                for (String key : keys) {
                    ZipEntry e = new ZipEntry(key);
                    e.setTime(entryTime());
                    zip.putNextEntry(e);
                    try (InputStream in = entries.get(key).open()) {
                        if (in == null) throw new IOException("cannot open " + key);
                        for (int n; (n = in.read(buf)) >= 0; ) zip.write(buf, 0, n);
                    }
                    zip.closeEntry();
                }
                zip.finish();
            }
            return store(base, tmp, hex(digest.digest()));
        } finally {
            Files.deleteIfExists(tmp.toPath());
        }
    }

    /**
     * Writes a deterministic ZIP archive of a directory to {@code to} (used for wrapping adopted content), with the
     * fastest compression, as such content is often large.
     */
    public static void zipDirectory(File directory, File to) throws IOException {
        try (ZipOutputStream zip = new ZipOutputStream(new java.io.BufferedOutputStream(new FileOutputStream(to), 65536))) {
            zip.setLevel(java.util.zip.Deflater.BEST_SPEED);
            zipTree(fileNode(directory), zip, "", 0);
            zip.finish();
        }
    }

    /** A new temporary file name in the store of {@code workspace}, which is created when missing. */
    public static File tempFile(File workspace) throws IOException {
        File base = localDir(workspace);
        if (!base.isDirectory() && !base.mkdirs() && !base.isDirectory()) throw new IOException("cannot create " + base);
        return new File(base, ".tmp-" + UUID.randomUUID());
    }

    /**
     * The time of every entry of a ZIP archive the store writes, so that the same files give the same archive:
     * 1980-01-01 00:00 local time, which ZipEntry writes as that DOS time whatever the time zone.
     */
    static long entryTime() {
        return new java.util.GregorianCalendar(1980, java.util.Calendar.JANUARY, 1).getTimeInMillis();
    }

    private static void zipTree(Node node, ZipOutputStream zip, String rel, int depth) throws IOException {
        if (depth > MAX_DEPTH) {
            throw new IOException("the folder is nested too deeply: " + rel);
        }
        List<Node> children = new ArrayList<>(node.children());
        children.sort(Comparator.comparing(Node::name));
        for (Node child : children) {
            String childName = child.name();
            if (!isSafeEntryName(childName)) {
                throw new IOException("invalid file name in the folder: " + childName);
            }
            String childRel = rel.isEmpty() ? childName : rel + "/" + childName;
            if (child.isDirectory()) {
                zipTree(child, zip, childRel, depth + 1);
                continue;
            }
            ZipEntry e = new ZipEntry(childRel);
            e.setTime(entryTime());
            zip.putNextEntry(e);
            try (InputStream in = child.open()) {
                if (in == null) {
                    throw new IOException("cannot open " + childRel);
                }
                byte[] buf = new byte[64 * 1024];
                for (int n; (n = in.read(buf)) > 0; ) zip.write(buf, 0, n);
            }
            zip.closeEntry();
        }
    }

    public static boolean isSafeEntryName(String name) {
        return name != null && !name.isEmpty() && !name.equals(".") && !name.equals("..")
                && name.indexOf('/') < 0 && name.indexOf('\\') < 0 && name.indexOf('\0') < 0;
    }

    /**
     * The file name of a copied archive: the sanitized name with its ".zip" or ".mcmodpack" extension (".zip" when it
     * has neither). Any name works: the engine reads every local file as a ZIP archive.
     */
    public static String archiveName(String displayName) {
        String n = displayName == null ? "" : displayName.trim();
        String ext = ".zip";
        if (n.toLowerCase(java.util.Locale.ROOT).endsWith(".mcmodpack")) {
            ext = ".mcmodpack";
        }
        if (n.toLowerCase(java.util.Locale.ROOT).endsWith(ext)) {
            n = n.substring(0, n.length() - ext.length());
        }
        n = sanitize(n);
        if (n.isEmpty()) {
            n = "package";
        }
        return n + ext;
    }

    public static String folderName(String displayName) {
        String n = sanitize(displayName);
        return n.isEmpty() ? "package" : n;
    }

    public static String sanitize(String name) {
        String s = name == null ? "" : name.trim();
        StringBuilder b = new StringBuilder();
        for (int i = 0; i < s.length(); i++) {
            char c = s.charAt(i);
            boolean ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')
                    || c == '.' || c == '_' || c == '-';
            b.append(ok ? c : '_');
        }
        String out = b.toString();
        while (out.startsWith(".")) {
            out = out.substring(1);
        }
        if (out.length() > MAX_NAME_LENGTH) {
            out = out.substring(out.length() - MAX_NAME_LENGTH);
        }
        return out;
    }

    private static void copy(InputStream in, OutputStream out, MessageDigest digest) throws IOException {
        byte[] buf = new byte[64 * 1024];
        int n;
        while ((n = in.read(buf)) > 0) {
            digest.update(buf, 0, n);
            out.write(buf, 0, n);
        }
    }

    private static MessageDigest sha256() throws IOException {
        try {
            return MessageDigest.getInstance("SHA-256");
        } catch (NoSuchAlgorithmException e) {
            throw new IOException(e);
        }
    }

    private static String hex(byte[] bytes) {
        return ByteString.of(bytes).hex();
    }

}

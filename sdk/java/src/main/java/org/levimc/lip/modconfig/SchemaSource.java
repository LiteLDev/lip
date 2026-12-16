package org.levimc.lip.modconfig;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.levimc.lip.engine.TextFormats;
import org.levimc.lip.host.Host;

import java.io.File;
import java.io.IOException;
import java.net.URI;
import java.net.URISyntaxException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.LinkOption;
import java.nio.file.Path;
import java.nio.file.Paths;
import java.nio.file.StandardCopyOption;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.Locale;

/**
 * Where the schemas of a mod come from, and how they are read (lip-tui(1), "Schemas"). A schema is a file inside
 * the mod directory, or an https URL, which is fetched on every use and kept in a cache that serves when a
 * request fails. Anything else (another scheme, an absolute path, a reference with a colon) is not used.
 */
public final class SchemaSource {
    /** Gets the body of an https URL. */
    public interface Fetch {
        byte[] get(String url) throws IOException;
    }

    /** The reference a file writes: its schema member or key, or a Taplo-style directive of a TOML file. */
    public static final class Reference {
        private final String value;

        public String value() {
            return value;
        }

        private final boolean member;

        /** Whether it is the member or the key {@code $schema}, as opposed to a directive. */
        public boolean member() {
            return member;
        }

        Reference(String value, boolean member) {
            this.value = value;
            this.member = member;
        }
    }

    /** Bounds the body of a schema got from a URL. */
    public static final int MAX_SCHEMA_SIZE = 8 << 20;

    private final File modDir;
    private final Fetch fetch;
    private final File cacheDir;
    private final Host host;

    /**
     * @param modDir   the mod directory; the schemas that are files are inside it
     * @param fetch    gets an https URL; null forbids them
     * @param cacheDir keeps what {@code fetch} got (the {@code http-<H>} entries of lip-userspace(7), "Cache"), and serves when a request
     *                 fails; null means no cache
     */
    public SchemaSource(File modDir, Fetch fetch, File cacheDir) {
        this.modDir = modDir;
        this.fetch = fetch;
        this.cacheDir = cacheDir;
        this.host = null;
    }

    /**
     * The schemas of the mod directory {@code modDirectory} (lip-sdk(3), "modconfig": {@code SchemaSource
     * { modDirectory, host }}): those that are https URLs are fetched with the transport of {@code host} and kept in
     * its cache directory as {@code http-<H>} entries (lip-userspace(7), "Cache").
     */
    public SchemaSource(File modDirectory, Host host) {
        this.modDir = modDirectory;
        this.host = host;
        this.fetch = SchemaFetch.https(host.environment().transport());
        this.cacheDir = host.environment().cacheDir();
    }

    /** The mod directory. */
    public File modDirectory() {
        return modDir;
    }

    /** The host whose transport and cache serve the https schemas; null for a source made of a {@link Fetch}. */
    public Host host() {
        return host;
    }

    /**
     * The schema reference that a file writes: for a JSON file, the string member {@code $schema} of its object;
     * for a TOML file, the first {@code #:schema} line of the comments that start it (as Taplo reads it), or else
     * the string key {@code $schema}. Null when the file writes none.
     */
    public static Reference writtenReference(String format, String text, JsonElement value) {
        if (ConfigFiles.FORMAT_TOML.equals(format)) {
            String ref = directive(text);
            if (ref != null) return new Reference(ref, false);
        }
        if (value != null && value.isJsonObject()) {
            JsonObject o = value.getAsJsonObject();
            JsonElement m = o.get("$schema");
            if (m != null && m.isJsonPrimitive() && m.getAsJsonPrimitive().isString()) {
                return new Reference(m.getAsString(), true);
            }
        }
        return null;
    }

    /** The rest of the first line that starts with "#:schema" among the comment and blank lines that start a TOML text. */
    private static String directive(String text) {
        if (text.startsWith("﻿")) text = text.substring(1);
        for (String raw : text.split("\n", -1)) {
            String line = trim(stripCr(raw));
            if (line.isEmpty()) continue;
            if (!line.startsWith("#")) return null;
            if (line.startsWith("#:schema")) {
                String rest = line.substring("#:schema".length());
                if (rest.isEmpty() || rest.charAt(0) == ' ' || rest.charAt(0) == '\t') {
                    String ref = trim(rest);
                    return ref.isEmpty() ? null : ref;
                }
            }
        }
        return null;
    }

    private static String stripCr(String s) {
        int end = s.length();
        while (end > 0 && s.charAt(end - 1) == '\r') end--;
        return s.substring(0, end);
    }

    private static String trim(String s) {
        int a = 0, b = s.length();
        while (a < b && (s.charAt(a) == ' ' || s.charAt(a) == '\t')) a++;
        while (b > a && (s.charAt(b - 1) == ' ' || s.charAt(b - 1) == '\t')) b--;
        return s.substring(a, b);
    }

    /** The name of the schema found next to a file that writes no reference: {@code <stem>.schema.json}. */
    public static String defaultReference(String fileName) {
        int dot = fileName.lastIndexOf('.');
        return (dot > 0 ? fileName.substring(0, dot) : fileName) + ".schema.json";
    }

    /**
     * The location of a schema reference: an https URL, or a file of the directory of the file (a {@code file:}
     * URI).
     */
    URI resolve(File file, String ref) throws SchemaException {
        if (ref.startsWith("https://")) {
            try {
                URI u = new URI(ref);
                if (u.getHost() == null || u.getHost().isEmpty()) throw new SchemaException(ref + " is not a URL.");
                return u;
            } catch (URISyntaxException e) {
                throw new SchemaException(ref + " is not a URL.");
            }
        }
        if (ref.startsWith("/") || ref.startsWith("\\") || ref.contains(":")) {
            throw new SchemaException(ref + " is neither an https URL nor a file of the mod.");
        }
        try {
            URI rel = new URI(null, null, ref.replace('\\', '/'), null);
            return directoryUri(file.getParentFile()).resolve(rel);
        } catch (URISyntaxException e) {
            throw new SchemaException(ref + " is not a relative reference.");
        }
    }

    private static URI directoryUri(File dir) {
        String p = dir.toPath().toAbsolutePath().toString().replace(File.separatorChar, '/');
        if (!p.startsWith("/")) p = "/" + p;
        if (!p.endsWith("/")) p += "/";
        try {
            return new URI("file", null, p, null);
        } catch (URISyntaxException e) {
            throw new IllegalStateException(e);
        }
    }

    /** Reads the document at an absolute {@code file:} or {@code https:} URI (without fragment). */
    JsonElement load(String loc) throws SchemaException {
        URI u;
        try {
            u = new URI(loc);
        } catch (URISyntaxException e) {
            throw new SchemaException(loc + " is not a URL.");
        }
        byte[] body;
        String scheme = u.getScheme() == null ? "" : u.getScheme().toLowerCase(Locale.ROOT);
        if (scheme.equals("file")) body = file(u);
        else if (scheme.equals("https")) body = https(loc);
        else throw new SchemaException(loc + " is neither an https URL nor a file of the mod.");
        String text;
        try {
            text = TextFormats.utf8(body);
        } catch (IllegalArgumentException e) {
            throw new SchemaException(loc + " is not UTF-8 text.");
        }
        try {
            return ConfigParser.parse(ConfigFiles.FORMAT_JSON, text);
        } catch (ConfigException e) {
            throw new SchemaException(loc + " is not a JSON Schema: " + e.getMessage());
        }
    }

    /** Reads a file of the mod directory; one outside it, a directory or a file that is not there is not used. */
    private byte[] file(URI u) throws SchemaException {
        Path path;
        try {
            path = Paths.get(u);
        } catch (RuntimeException e) {
            throw new SchemaException(u + " is not a file of the mod.");
        }
        try {
            Path base = modDir.toPath().toRealPath();
            Path real = path.toRealPath();
            if (!ConfigFiles.within(base, real)) throw new SchemaException(path + " is not in the directory of the mod.");
            if (!Files.isRegularFile(real, LinkOption.NOFOLLOW_LINKS)) throw new SchemaException("There is no file " + path + ".");
            if (Files.size(real) > MAX_SCHEMA_SIZE) throw new SchemaException(path + " is too large.");
            return Files.readAllBytes(real);
        } catch (java.nio.file.NoSuchFileException e) {
            throw new SchemaException("There is no file " + path + ".");
        } catch (IOException e) {
            throw new SchemaException("Cannot read " + path + ": " + e.getMessage());
        }
    }

    /**
     * The cache entry of a URL (lip-userspace(7), "Cache"): {@code http-} and the lowercase hexadecimal SHA-256 of
     * the URL without its fragment, in UTF-8.
     */
    static String cacheEntryName(String url) {
        try {
            int hash = url.indexOf('#');
            String key = hash < 0 ? url : url.substring(0, hash);
            byte[] sum = MessageDigest.getInstance("SHA-256").digest(key.getBytes(StandardCharsets.UTF_8));
            StringBuilder b = new StringBuilder("http-");
            for (int i = 0; i < sum.length; i++) b.append(String.format("%02x", sum[i] & 0xff));
            return b.toString();
        } catch (NoSuchAlgorithmException e) {
            throw new IllegalStateException(e);
        }
    }

    /**
     * Writes a cache entry through a {@code .tmp} file of a name no other process uses, then renames it
     * (lip-userspace(7), "Cache").
     */
    private static void keep(File entry, byte[] body) throws IOException {
        File dir = entry.getAbsoluteFile().getParentFile();
        if (!dir.isDirectory() && !dir.mkdirs()) throw new IOException("cannot create " + dir);
        File tmp = File.createTempFile(entry.getName() + "-", ".tmp", dir);
        try {
            Files.write(tmp.toPath(), body);
            Files.move(tmp.toPath(), entry.toPath(), StandardCopyOption.REPLACE_EXISTING,
                    StandardCopyOption.ATOMIC_MOVE);
        } finally {
            Files.deleteIfExists(tmp.toPath());
        }
    }

    /** Gets a URL and keeps the body; when the request fails, the kept one. */
    private byte[] https(String loc) throws SchemaException {
        File cached = cacheDir == null ? null : new File(cacheDir, cacheEntryName(loc));
        IOException failure;
        if (fetch == null) {
            failure = new IOException("downloads are not allowed");
        } else {
            try {
                byte[] body = fetch.get(loc);
                if (cached != null) {
                    try {
                        keep(cached, body);
                    } catch (IOException ignored) {
                        // The cache is only a convenience.
                    }
                }
                return body;
            } catch (IOException e) {
                failure = e;
            }
        }
        if (cached != null && cached.isFile()) {
            try {
                return Files.readAllBytes(cached.toPath());
            } catch (IOException ignored) {
                // Fall through to the failure of the request.
            }
        }
        throw new SchemaException("Cannot get " + loc + ": " + failure.getMessage());
    }
}

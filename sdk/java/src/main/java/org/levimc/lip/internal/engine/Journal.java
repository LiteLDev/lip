package org.levimc.lip.internal.engine;

import org.levimc.lip.Cancel;
import org.levimc.lip.Reporter;
import org.levimc.lip.internal.toml.TextFormats;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import java.io.Closeable;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.io.RandomAccessFile;
import java.nio.channels.FileChannel;
import java.nio.charset.StandardCharsets;
import java.nio.file.AccessDeniedException;
import java.nio.file.Files;
import java.nio.file.LinkOption;
import java.nio.file.NoSuchFileException;
import java.nio.file.Path;
import java.nio.file.StandardCopyOption;
import java.nio.file.StandardOpenOption;
import java.security.SecureRandom;
import java.time.Instant;
import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.Collections;
import java.util.Comparator;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;

/**
 * The workspace lock (workspace 7.2) and journal (7.3): every change of an operation is recorded
 * before it is made, so that it can be completed or undone (7.5), also by the next operation after
 * a crash. Held for one operation; closing it releases the lock.
 */
final class Journal implements Closeable {
    static final String DIR = ".lip", FILE = DIR + "/journal", STATE_TMP = DIR + "/state.json.tmp";
    private static final LinkOption NOFOLLOW = LinkOption.NOFOLLOW_LINKS;
    private static final SecureRandom RANDOM = new SecureRandom();

    final File root;
    private final String key;
    private final RandomAccessFile lockFile;
    private final List<JsonObject> records = new ArrayList<>();
    private final Set<String> onCommit = new HashSet<>();
    private OutputStream out;
    private boolean closed;

    private Journal(File root, String key, RandomAccessFile lockFile) {
        this.root = root;
        this.key = key;
        this.lockFile = lockFile;
    }

    /** The operations of this process that hold or wait for the lock of one workspace. */
    private static final class Gate {
        boolean held;
        final ArrayDeque<Object> queue = new ArrayDeque<>();
    }

    private static final Map<String, Gate> GATES = new HashMap<>();

    /** Names the workspace {@code root}, however its path is written. */
    static String key(File root) throws PackageException {
        try {
            String key = new File(root, DIR).getCanonicalPath();
            return File.separatorChar == '\\' ? key.toLowerCase(Locale.ROOT) : key;
        } catch (IOException e) {
            throw io("Cannot lock the workspace " + root, e);
        }
    }

    private static PackageException locked(File root) {
        return new PackageException(PackageException.Kind.WORKSPACE_LOCKED, null, "Another operation holds the workspace " + root);
    }

    private static void release(String key) {
        synchronized (GATES) {
            Gate g = GATES.get(key);
            if (g == null) return;
            g.held = false;
            if (g.queue.isEmpty()) GATES.remove(key);
            GATES.notifyAll();
        }
    }

    /** Whether an operation of this process holds the lock of {@code root}. */
    static boolean heldHere(File root) {
        try {
            String key = key(root);
            synchronized (GATES) {
                Gate g = GATES.get(key);
                return g != null && g.held;
            }
        } catch (PackageException e) {
            return false;
        }
    }

    /**
     * Takes the workspace lock: {@code WORKSPACE_LOCKED} when another process or operation holds it.
     */
    static Journal lock(File root) throws PackageException {
        String key = key(root);
        synchronized (GATES) {
            if (GATES.containsKey(key)) throw locked(root);
            Gate g = new Gate();
            g.held = true;
            GATES.put(key, g);
        }
        Journal j = null;
        try {
            j = take(root, key);
            if (j == null) throw locked(root);
            return j;
        } finally {
            if (j == null) release(key);
        }
    }

    /**
     * Takes the workspace lock, waiting behind the operations of this process that wait already and while another
     * process holds it (lip-sdk(3), "Concurrent operations").
     */
    static Journal lockWaiting(File root, Cancel cancel) throws PackageException {
        PackageException.checkCancel(cancel);
        String key = key(root);
        Object turn = new Object();
        Runnable wake = () -> {
            synchronized (GATES) {
                GATES.notifyAll();
            }
        };
        try (Cancel.Handle ignored = Parallel.onCancel(cancel, wake)) {
            synchronized (GATES) {
                Gate g = GATES.get(key);
                if (g == null) GATES.put(key, g = new Gate());
                g.queue.add(turn);
                boolean mine = false;
                try {
                    while (g.held || g.queue.peek() != turn) {
                        PackageException.checkCancel(cancel);
                        GATES.wait();
                    }
                    PackageException.checkCancel(cancel);
                    g.held = mine = true;
                } catch (InterruptedException e) {
                    Thread.currentThread().interrupt();
                    throw new PackageException(PackageException.Kind.CANCELLED, "The task was cancelled");
                } finally {
                    g.queue.remove(turn);
                    if (!mine) {
                        if (!g.held && g.queue.isEmpty()) GATES.remove(key);
                        GATES.notifyAll();
                    }
                }
            }
        }
        Journal j = null;
        try {
            for (long pause = 10; (j = take(root, key)) == null; pause = Math.min(pause * 2, 250)) {
                Parallel.sleep(pause, cancel);
            }
            return j;
        } finally {
            if (j == null) release(key);
        }
    }

    /** The lock on the file, or null when another process holds it. */
    private static Journal take(File root, String key) throws PackageException {
        File dir = new File(root, DIR), file = new File(dir, "lock");
        RandomAccessFile f = null;
        boolean acquired = false;
        try {
            if (!dir.isDirectory() && !dir.mkdirs() && !dir.isDirectory()) throw new IOException("cannot create " + dir);
            try {
                f = new RandomAccessFile(file, "rw");
            } catch (java.io.FileNotFoundException e) {
                if (heldUnshared(file)) return null;
                throw e;
            }
            if (f.getChannel().tryLock() != null) {
                acquired = true;
                return new Journal(root, key, f);
            }
            return null;
        } catch (java.nio.channels.OverlappingFileLockException e) {
            return null;
        } catch (IOException e) {
            throw io("Cannot lock the workspace " + root, e);
        } finally {
            if (!acquired) closeQuietly(f);
        }
    }

    /**
     * Whether opening {@code file}, which failed, did so because another process has it open with a share mode of 0
     * (Windows), rather than because it is missing or access to it is denied.
     */
    private static boolean heldUnshared(File file) {
        if (File.separatorChar != '\\') return false;
        try (FileChannel ignored = FileChannel.open(file.toPath(), StandardOpenOption.READ, StandardOpenOption.WRITE)) {
            return true; // It was closed just now.
        } catch (NoSuchFileException | AccessDeniedException e) {
            return false;
        } catch (IOException e) {
            return true;
        }
    }

    static boolean exists(File root) {
        return new File(root, FILE).exists();
    }

    /** Recovers an interrupted operation (7.5): completes it when it committed, else undoes it. */
    void recover(Reporter listener) throws PackageException {
        records.clear();
        try {
            String text = new String(Files.readAllBytes(file(FILE).toPath()), StandardCharsets.UTF_8);
            int end = text.lastIndexOf('\n');
            for (String line : end < 0 ? new String[0] : text.substring(0, end).split("\n", -1)) {
                JsonObject r = parse(line);
                if (r != null) records.add(r);
            }
        } catch (IOException e) {
            throw io("Cannot read the journal", e);
        }
        boolean committed = false;
        for (JsonObject r : records) committed |= op(r).equals("Commit");
        listener.warning("Recovering an interrupted operation: " + (committed ? "completing it" : "undoing it"));
        if (committed) complete();
        else undo();
    }

    /** A valid record of a journal line, or null (7.3: other lines are ignored). */
    private JsonObject parse(String line) {
        try {
            JsonElement v = TextFormats.parseJson(line.getBytes(StandardCharsets.UTF_8));
            JsonObject o = v.getAsJsonObject();
            String op = Manifest.string(o, "op", true);
            if (op.equals("Commit")) return o;
            if (!op.matches("Begin|CreateDirectory|CreateFile|Backup|DeleteDirectoryOnCommit")) return null;
            String p = Manifest.string(o, "path", true);
            if (!safe(p) || hasLinkedParent(p)) return null;
            if (op.equals("Backup")) {
                String to = Manifest.string(o, "to", true);
                if (!safe(to) || hasLinkedParent(to)) return null;
            }
            return o;
        } catch (RuntimeException e) {
            return null;
        }
    }

    /** Whether {@code p} is a relative path that stays inside the workspace. */
    boolean safe(String p) {
        return isSafe(p);
    }

    static boolean isSafe(String p) {
        if (p == null || p.startsWith("/") || p.indexOf('\0') >= 0 || p.indexOf('\\') >= 0) return false;
        return !("/" + p + "/").contains("/../");
    }

    /** Refuses to record a change of {@code p} that no record may name. */
    private void check(String p) throws PackageException {
        if (!safe(p) || hasLinkedParent(p)) throw new PackageException(PackageException.Kind.CONFLICT, null, "A package operation cannot change " + p);
    }

    private static String op(JsonObject r) {
        return r.get("op").getAsString();
    }

    private static String path(JsonObject r, String member) {
        return r.get(member).getAsString();
    }

    /** Starts the journal with a "Begin" record; an existing journal is never overwritten (7.4 step 5). */
    void begin() throws PackageException {
        records.clear();
        onCommit.clear();
        try {
            if (!file(FILE).createNewFile()) throw new IOException("a journal already exists");
            out = new FileOutputStream(file(FILE), true);
        } catch (IOException e) {
            throw io("Cannot create the journal", e);
        }
        append(record("Begin", "", Instant.now().toString()));
    }

    private static JsonObject record(String op, String path, String to) {
        JsonObject r = new JsonObject();
        r.addProperty("op", op);
        if (path != null) r.addProperty("path", path);
        if (to != null) r.addProperty("to", to);
        return r;
    }

    /** Appends a record and hands it to the operating system before the change it records. */
    private void append(JsonObject r) throws PackageException {
        try {
            out.write((r + "\n").getBytes(StandardCharsets.UTF_8));
            out.flush();
            records.add(r);
        } catch (IOException e) {
            throw io("Cannot write the journal", e);
        }
    }

    void createDirectory(String path) throws PackageException {
        check(path);
        append(record("CreateDirectory", path, null));
        if (!file(path).mkdir()) throw io("Cannot create the directory " + path, null);
    }

    /** Writes a file, backing up the one it replaces. */
    void writeFile(String path, InputStream in) throws PackageException {
        try (InputStream src = in) {
            check(path);
            if (Files.exists(file(path).toPath(), NOFOLLOW)) deleteFile(path);
            append(record("CreateFile", path, null));
            Files.copy(src, file(path).toPath());
        } catch (IOException e) {
            throw io("Cannot write " + path, e);
        }
    }

    interface Content {
        InputStream open() throws IOException, PackageException;
    }

    /**
     * Writes files that do not overlap: records all of them at once, then writes several at a time. Returns when
     * every write has ended; the failure of the earliest is thrown, and {@link #undo} undoes them all.
     */
    void writeFiles(List<String> paths, List<Content> contents, Cancel cancel) throws PackageException {
        String[] backups = new String[paths.size()];
        List<JsonObject> batch = new ArrayList<>();
        for (int i = 0; i < paths.size(); i++) {
            String path = paths.get(i);
            check(path);
            if (Files.exists(file(path).toPath(), NOFOLLOW)) {
                do {
                    backups[i] = path + String.format(Locale.ROOT, ".%08x.bak", RANDOM.nextInt());
                } while (Files.exists(file(backups[i]).toPath(), NOFOLLOW));
                batch.add(record("Backup", path, backups[i]));
            }
            batch.add(record("CreateFile", path, null));
        }
        StringBuilder b = new StringBuilder();
        for (JsonObject r : batch) b.append(r).append('\n');
        try {
            out.write(b.toString().getBytes(StandardCharsets.UTF_8));
            out.flush();
            records.addAll(batch);
        } catch (IOException e) {
            throw io("Cannot write the journal", e);
        }
        List<Parallel.Task> tasks = new ArrayList<>();
        for (int i = 0; i < paths.size(); i++) {
            String path = paths.get(i), to = backups[i];
            Content content = contents.get(i);
            tasks.add(() -> {
                try (InputStream src = content.open()) {
                    Path at = file(path).toPath();
                    if (to != null) {
                        try {
                            Files.move(at, file(to).toPath(), StandardCopyOption.ATOMIC_MOVE);
                        } catch (IOException e) {
                            throw io("Cannot delete or replace " + path, e);
                        }
                    }
                    try {
                        Files.copy(src, at);
                    } catch (IOException e) {
                        throw io("Cannot write " + path, e);
                    }
                } catch (IOException e) {
                    throw io("Cannot write " + path, e);
                }
            });
        }
        Parallel.each(tasks, cancel);
    }

    /** Deletes a file (or link) by renaming it to a backup that is deleted when the operation completes. */
    void deleteFile(String path) throws PackageException {
        check(path);
        String to;
        do {
            to = path + String.format(Locale.ROOT, ".%08x.bak", RANDOM.nextInt());
        } while (Files.exists(file(to).toPath(), NOFOLLOW));
        append(record("Backup", path, to));
        try {
            Files.move(file(path).toPath(), file(to).toPath(), StandardCopyOption.ATOMIC_MOVE);
        } catch (IOException e) {
            throw io("Cannot delete or replace " + path, e);
        }
    }

    void deleteDirectoryOnCommit(String path) throws PackageException {
        if (onCommit.contains(path)) return;
        check(path);
        onCommit.add(path);
        append(record("DeleteDirectoryOnCommit", path, null));
    }

    /**
     * Commits (7.4 steps 7-9): writes the state file as {@code state.json.tmp}, appends "Commit", renames it to
     * {@code state.json} and completes. When the rename fails, the journal loses its "Commit" (the caller undoes it).
     */
    void commit(byte[] state) throws PackageException {
        File tmp = file(STATE_TMP);
        try (FileOutputStream o = new FileOutputStream(tmp)) {
            o.write(state);
            o.getFD().sync();
        } catch (IOException e) {
            throw io("Cannot write " + STATE_TMP, e);
        }
        append(record("Commit", null, null));
        try {
            Files.move(tmp.toPath(), file(StateFile.PATH).toPath(), StandardCopyOption.REPLACE_EXISTING, StandardCopyOption.ATOMIC_MOVE);
        } catch (IOException e) {
            records.remove(records.size() - 1);
            rewrite(new ArrayList<>(records)); // the caller then undoes
            throw io("Cannot replace the state file", e);
        }
        complete();
    }

    /** Completes a committed operation (7.5). Files and directories that cannot be deleted stay. */
    private void complete() throws PackageException {
        closeOut();
        File tmp = file(STATE_TMP);
        if (tmp.exists()) {
            try {
                Files.move(tmp.toPath(), file(StateFile.PATH).toPath(), StandardCopyOption.REPLACE_EXISTING, StandardCopyOption.ATOMIC_MOVE);
            } catch (IOException e) {
                throw io("Cannot replace the state file", e);
            }
        }
        List<String> dirs = new ArrayList<>();
        for (JsonObject r : records) {
            if (op(r).equals("Backup")) deleteQuietly(file(path(r, "to")).toPath());
            if (op(r).equals("DeleteDirectoryOnCommit")) dirs.add(path(r, "path"));
        }
        dirs.sort(Comparator.comparingInt(String::length).reversed());
        for (String d : dirs) {
            if (!d.isEmpty() && Files.isDirectory(file(d).toPath(), NOFOLLOW)) file(d).delete(); // only when empty
        }
        file(FILE).delete();
        records.clear();
    }

    /**
     * Undoes the operation (7.5) from its last record to its first. Records that cannot be undone stay in a
     * rewritten journal (with the directories above them) and make this fail with {@code RECOVERY_FAILED}.
     */
    void undo() throws PackageException {
        closeOut();
        deleteQuietly(file(STATE_TMP).toPath());
        List<JsonObject> kept = new ArrayList<>();
        Set<String> keptAbove = new HashSet<>();
        // The backups of each path, in the order of the records; those after the current record are dropped.
        Map<String, List<String>> backups = new HashMap<>();
        for (JsonObject r : records) {
            if (op(r).equals("Backup")) backups.computeIfAbsent(path(r, "path"), k -> new ArrayList<>()).add(path(r, "to"));
        }
        for (int i = records.size() - 1; i >= 0; i--) {
            JsonObject r = records.get(i);
            String op = op(r), p = r.has("path") ? path(r, "path") : null;
            Path at = p == null ? null : file(p).toPath();
            boolean done = true;
            if (op.equals("Backup")) {
                List<String> b = backups.get(p);
                b.remove(b.size() - 1);
            }
            try {
                if (op.equals("CreateFile") && Files.exists(at, NOFOLLOW) && !backupLost(backups.get(p))) {
                    Files.delete(at);
                } else if (op.equals("Backup") && Files.exists(file(path(r, "to")).toPath(), NOFOLLOW)) {
                    Files.deleteIfExists(at);
                    Files.move(file(path(r, "to")).toPath(), at, StandardCopyOption.ATOMIC_MOVE);
                } else if (op.equals("CreateDirectory")) {
                    done = !keptAbove.contains(p);
                    if (done && Files.isDirectory(at, NOFOLLOW)) file(p).delete(); // only when empty
                }
            } catch (IOException | RuntimeException e) {
                done = false;
            }
            if (!done) {
                kept.add(r);
                for (int s = p.indexOf('/'); s >= 0; s = p.indexOf('/', s + 1)) keptAbove.add(p.substring(0, s));
            }
        }
        if (kept.isEmpty()) {
            file(FILE).delete();
            records.clear();
            return;
        }
        kept.add(record("Begin", "", null));
        Collections.reverse(kept);
        rewrite(kept);
        throw new PackageException(PackageException.Kind.RECOVERY_FAILED, null,
                (kept.size() - 1) + " changes of the operation cannot be undone; the journal keeps them");
    }

    private boolean backupLost(List<String> before) {
        if (before == null) return false;
        for (String to : before) {
            if (!Files.exists(file(to).toPath(), NOFOLLOW)) return true;
        }
        return false;
    }

    private void rewrite(List<JsonObject> list) throws PackageException {
        StringBuilder b = new StringBuilder();
        for (JsonObject r : list) b.append(r).append('\n');
        try {
            closeOut();
            TextFormats.writeAtomically(file(FILE), b.toString().getBytes(StandardCharsets.UTF_8));
            records.clear();
            records.addAll(list);
        } catch (IOException e) {
            throw io("Cannot rewrite the journal", e);
        }
    }

    File file(String path) {
        return resolve(root, path);
    }

    static File resolve(File root, String path) {
        if (path.isEmpty()) return root;
        return new File(root, path);
    }

    private boolean hasLinkedParent(String path) {
        for (int end = path.indexOf('/'); end >= 0; end = path.indexOf('/', end + 1)) {
            if (Files.isSymbolicLink(file(path.substring(0, end)).toPath())) return true;
        }
        return false;
    }

    private static void deleteQuietly(Path p) {
        try {
            Files.deleteIfExists(p);
        } catch (IOException ignored) {
        }
    }

    private void closeOut() {
        closeQuietly(out);
        out = null;
    }

    private static void closeQuietly(Closeable c) {
        try {
            if (c != null) c.close();
        } catch (IOException ignored) {
        }
    }

    static PackageException io(String message, Exception cause) {
        return new PackageException(PackageException.Kind.IO, null,
                message + (cause == null ? "" : ": " + cause.getMessage()), cause);
    }

    @Override
    public void close() {
        closeOut();
        closeQuietly(lockFile);
        if (!closed) {
            closed = true;
            release(key);
        }
    }
}

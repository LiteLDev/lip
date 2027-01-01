package org.levimc.lip.internal.engine;

import static org.junit.Assert.assertArrayEquals;
import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertTrue;

import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.util.Collections;
import java.util.zip.ZipEntry;
import java.util.zip.ZipOutputStream;

/** A nested archive is copied to a {@code <N>.tmp} file of the cache directory, never of the system's (userspace 3). */
public class ArchiveNestedTest {
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private static byte[] zip(String name, byte[] content) throws IOException {
        ByteArrayOutputStream out = new ByteArrayOutputStream();
        try (ZipOutputStream z = new ZipOutputStream(out)) {
            z.putNextEntry(new ZipEntry(name));
            z.write(content);
            z.closeEntry();
        }
        return out.toByteArray();
    }

    @Test
    public void theTemporaryFileIsInTheCacheDirectoryAndClosingDeletesIt() throws Exception {
        File outerFile = tmp.newFile("outer.zip");
        try (FileOutputStream out = new FileOutputStream(outerFile)) {
            out.write(zip("inner.mcpack", zip("a.txt", "hello".getBytes(StandardCharsets.UTF_8))));
        }
        File cache = new File(tmp.getRoot(), "cache"); // missing: created
        try (Archive outer = Archive.zip(outerFile)) {
            Archive inner = Archive.nested(outer, "inner.mcpack", "inner", cache);
            String[] entries = cache.list();
            assertEquals(1, entries.length);
            assertTrue(entries[0], entries[0].endsWith(".tmp"));
            assertEquals(Collections.singletonList("a.txt"), inner.files());
            assertArrayEquals("hello".getBytes(StandardCharsets.UTF_8), inner.read("a.txt"));
            inner.close();
            assertEquals(0, cache.list().length);
        }
    }

    @Test
    public void aFileThatIsNoZipLeavesNoTemporaryFile() throws Exception {
        File outerFile = tmp.newFile("outer.zip");
        try (FileOutputStream out = new FileOutputStream(outerFile)) {
            out.write(zip("inner.mcpack", "not a zip".getBytes(StandardCharsets.UTF_8)));
        }
        File cache = tmp.newFolder("cache");
        try (Archive outer = Archive.zip(outerFile)) {
            Archive.nested(outer, "inner.mcpack", "inner", cache);
            throw new AssertionError("expected INVALID_PACKAGE");
        } catch (PackageException e) {
            assertEquals(PackageException.Kind.INVALID_PACKAGE, e.kind);
        }
        assertEquals(0, cache.list().length);
    }
}

package org.levimc.lip.sources;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.fail;

import org.levimc.lip.Cancel;
import org.levimc.lip.LipException;
import org.junit.Rule;
import org.junit.Test;
import org.junit.rules.TemporaryFolder;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.Arrays;
import java.util.zip.ZipEntry;
import java.util.zip.ZipOutputStream;

/** Directory and ZIP archives (lip-package(7), "Terms"). */
public class ArchiveSourcesTest {
    @Rule
    public TemporaryFolder tmp = new TemporaryFolder();

    private static String read(ArchiveSource s, String key) throws IOException {
        try (InputStream in = s.stream(key)) {
            ByteArrayOutputStream out = new ByteArrayOutputStream();
            byte[] buf = new byte[256];
            for (int n; (n = in.read(buf)) > 0; ) out.write(buf, 0, n);
            return new String(out.toByteArray(), StandardCharsets.UTF_8);
        }
    }

    private static void write(File f, String s) throws IOException {
        f.getParentFile().mkdirs();
        Files.write(f.toPath(), s.getBytes(StandardCharsets.UTF_8));
    }

    @Test
    public void aDirectoryIsItsRegularFilesInOrdinalOrderWithoutLinks() throws Exception {
        File root = tmp.newFolder("d");
        write(new File(root, "a/x"), "1");
        write(new File(root, "a.txt"), "22");
        write(new File(root, "B"), "");
        Files.createSymbolicLink(new File(root, "link").toPath(), new File(root, "a.txt").toPath());
        try (ArchiveSource s = new DirectorySource(root)) {
            assertEquals(Arrays.asList("B", "a.txt", "a/x"), s.files());
            assertEquals("22", read(s, "a.txt"));
            assertEquals(2, s.size("a.txt"));
            assertEquals(-1, s.size("link"));
            try {
                s.stream("link");
                fail();
            } catch (IOException expected) {
                // not a file of the source
            }
        }
    }

    private File zip(String... names) throws IOException {
        File f = tmp.newFile();
        try (ZipOutputStream z = new ZipOutputStream(new FileOutputStream(f))) {
            for (String n : names) {
                z.putNextEntry(new ZipEntry(n));
                if (!n.endsWith("/")) z.write(n.getBytes(StandardCharsets.UTF_8));
                z.closeEntry();
            }
        }
        return f;
    }

    @Test
    public void aZipArchiveIsItsFilesInEntryOrder() throws Exception {
        try (ZipSource s = ZipSource.open(zip("z.txt", "dir/", "dir/a.txt", "b"))) {
            assertEquals(Arrays.asList("z.txt", "dir/a.txt", "b"), s.files());
            assertEquals("dir/a.txt", read(s, "dir/a.txt"));
            assertEquals(9, s.size("dir/a.txt"));
            assertEquals(-1, s.size("dir"));
            try {
                s.stream("dir");
                fail();
            } catch (IOException expected) {
                // a directory is no file of the source
            }
        }
    }

    @Test
    public void anInvalidZipArchiveIsRefused() throws Exception {
        File notZip = tmp.newFile();
        write(notZip, "not a zip archive at all, just text that is long enough");
        for (File f : new File[] {notZip, zip("../evil"), zip("/abs"), zip("a\\b")}) {
            try {
                ZipSource.open(f).close();
                fail(f.getName());
            } catch (IOException expected) {
                // refused
            }
        }
    }

    @Test
    public void theModuleOpensArchivesAndReadsTheirFiles() throws Exception {
        File root = tmp.newFolder("module");
        write(new File(root, "a/b.txt"), "B");
        try (ArchiveSource s = Sources.directory(root)) {
            assertEquals(Arrays.asList("a/b.txt"), s.files());
            assertEquals("B", new String(s.open("a/b.txt", null), StandardCharsets.UTF_8));
            Cancel cancel = new Cancel();
            cancel.cancel();
            try {
                s.open("a/b.txt", cancel);
                fail();
            } catch (LipException e) {
                assertEquals("ERR_PKG_TASK_CANCELLED", e.code());
            }
            try {
                s.open("none", null);
                fail();
            } catch (LipException e) {
                assertEquals("ERR_PKG_OPERATION_FAILED", e.code());
            }
        }
        try (ArchiveSource z = Sources.zip(zip("z.txt", "dir/a.txt"))) {
            assertEquals(Arrays.asList("z.txt", "dir/a.txt"), z.files());
        }
        File notZip = new File(root, "x.zip");
        write(notZip, "x");
        try {
            Sources.zip(notZip);
            fail();
        } catch (LipException e) {
            assertEquals("ERR_PKG_OPERATION_FAILED", e.code());
        }
    }
}

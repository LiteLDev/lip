package org.levimc.lip.internal.engine;

import java.io.BufferedReader;
import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.nio.charset.StandardCharsets;
import java.util.Map;
import java.util.function.Consumer;

import org.levimc.lip.Cancel;
import org.levimc.lip.CommandRunner;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.Reporter;

/** A CommandRunner of tests, as lip runs hook commands on Linux and macOS: {@code sh -c <command>}, both streams to the output. */
public final class TestCommands implements CommandRunner {
    public static final TestCommands SH = new TestCommands();

    private TestCommands() {
    }

    @Override
    public int run(File dir, String command, Map<String, String> env, Reporter output, Cancel cancel) throws LipException {
        try {
            return runSh(dir, command, env, output == null ? l -> { } : output::info, cancel);
        } catch (IOException e) {
            throw new LipException(ErrorCodes.ERR_PKG_OPERATION_FAILED, e.getMessage(), e);
        }
    }

    /** The absolute path of a program of {@code PATH}, so that no test runs one of its working directory. */
    public static String program(String name) throws IOException {
        for (String dir : System.getenv().getOrDefault("PATH", System.getenv().getOrDefault("Path", "")).split(File.pathSeparator)) {
            for (String file : new String[] {name, name + ".exe"}) {
                File program = new File(dir, file);
                if (program.isAbsolute() && program.isFile() && program.canExecute()) return program.getPath();
            }
        }
        throw new IOException("there is no " + name + " in PATH");
    }

    private static int runSh(File dir, String command, Map<String, String> env, Consumer<String> output, Cancel cancel)
            throws IOException {
        ProcessBuilder b = new ProcessBuilder(program("sh"), "-c", command, "sh").directory(dir);
        b.environment().putAll(env);
        Process p;
        try {
            p = b.start();
        } catch (IOException e) {
            throw new IOException("cannot run sh: " + e.getMessage(), e);
        }
        try (Cancel.Handle h = cancel.onCancel(() -> kill(p.toHandle()))) {
            p.getOutputStream().close();
            Consumer<String> lines = output == null ? l -> { } : output;
            Thread err = pump(p.getErrorStream(), lines);
            Thread out = pump(p.getInputStream(), lines);
            int exit = p.waitFor();
            out.join();
            err.join();
            if (cancel.isCancelled()) throw new java.io.InterruptedIOException("cancelled");
            return exit;
        } catch (InterruptedException e) {
            p.destroyForcibly();
            throw new java.io.InterruptedIOException(e.toString());
        }
    }

    /** Kills {@code h} and its descendants, each right after its children are listed. */
    private static void kill(ProcessHandle h) {
        java.util.List<ProcessHandle> children = h.children().toList();
        h.destroyForcibly();
        for (ProcessHandle c : children) kill(c);
    }

    private static Thread pump(InputStream in, Consumer<String> lines) {
        Thread t = new Thread(() -> {
            try (BufferedReader r = new BufferedReader(new InputStreamReader(in, StandardCharsets.UTF_8))) {
                for (String line; (line = r.readLine()) != null; ) lines.accept(line);
            } catch (IOException ignored) {
                // the stream ends
            }
        });
        t.setDaemon(true);
        t.start();
        return t;
    }
}

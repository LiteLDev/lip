// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip;

import java.io.File;
import java.net.URI;
import java.util.List;
import java.util.Map;

/**
 * The SDK of lip: workspace operations through a {@link Host}, and static functions that need none. It is immutable,
 * holds nothing to release, and may be used for any number of workspaces and from several threads at once.
 */
public final class Lip {
    /** Fails with ERR_PKG_INVALID_ARGUMENT or ERR_PKG_INVALID_GITHUB_PROXY when {@code host} is not valid. */
    public Lip(Host host) throws LipException { throw new UnsupportedOperationException(); }

    public List<PlannedPackage> plan(File workspace, List<String> requests, boolean update, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void install(File workspace, List<String> requests, OperationOptions options, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void update(File workspace, List<String> requests, OperationOptions options, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void uninstall(File workspace, List<String> requests, OperationOptions options, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /** Plans a workspace setup without modifying the workspace and without calling {@code Confirmer}. */
    public SetupPlan planSetup(File workspace, SetupRequest request, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /**
     * Carries out a workspace setup. Host confirms {@link SetupPlan#leftOut()} from {@link #planSetup} before calling;
     * {@code Confirmer.confirmGame} is called before installing or changing the game.
     */
    public void setup(File workspace, SetupRequest request, OperationOptions options, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public InstalledList list(File workspace, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public List<InstalledPackage> packages(File workspace, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public GameVersion game(File workspace, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public boolean hasJournal(File workspace, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void recover(File workspace, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public List<String> adopt(File workspace, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public LocalPackage readLocal(File path, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public File store(File workspace, LocalPackage pkg, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public boolean releaseLocalOwner(File workspace, String pathPrefix, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public void cacheClean(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public long cacheSize(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    /** The refs of the git repository at {@code url} that start with one of {@code prefixes}, with their commits. */
    public Map<String, String> listRefs(URI url, List<String> prefixes, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public static boolean isValidId(String id) { throw new UnsupportedOperationException(); }

    public static boolean isValidVariant(String variant) { throw new UnsupportedOperationException(); }

    public static String packageKey(String id) { throw new UnsupportedOperationException(); }

    public static String identity(String id, String variant) { throw new UnsupportedOperationException(); }

    public static String displayId(String id) { throw new UnsupportedOperationException(); }

    public static PackageSpec parseSpec(String spec) { throw new UnsupportedOperationException(); }

    public static DependencyKey classifyDependency(String key, String value) throws LipException { throw new UnsupportedOperationException(); }

    public static DeepLink parseLink(String link) throws LipException { throw new UnsupportedOperationException(); }

    public static boolean isLink(String argument) { throw new UnsupportedOperationException(); }

    public static String linkFromArgs(List<String> arguments) { throw new UnsupportedOperationException(); }

    public static SemVer parseVersion(String version) { throw new UnsupportedOperationException(); }

    public static int compareVersions(String a, String b) { throw new UnsupportedOperationException(); }

    public static boolean isPrerelease(String version) { throw new UnsupportedOperationException(); }

    public static boolean isStable(String version) { throw new UnsupportedOperationException(); }

    public static boolean satisfies(String version, String range) { throw new UnsupportedOperationException(); }

    public static GameVersion parseGameVersion(String build) { throw new UnsupportedOperationException(); }

    public static boolean gamesEqual(String a, String b) { throw new UnsupportedOperationException(); }

    public static StreamArchiveReader openDirectory(File path) throws LipException { throw new UnsupportedOperationException(); }

    public static StreamArchiveReader openZip(File path) throws LipException { throw new UnsupportedOperationException(); }

    public static final String STATE_FILE_NAME = ".lip/state.json";
    public static final String JOURNAL_FILE_NAME = ".lip/journal";
    public static final String LOCK_FILE_NAME = ".lip/lock";

    public static PackageFile parsePackageFile(byte[] text) throws LipException { throw new UnsupportedOperationException(); }

    public static StateFile readState(File workspace) throws LipException { throw new UnsupportedOperationException(); }

    public static PackageFile initPackage(File directory, InitOptions options, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public static PackageFile migratePackage(File directory, Asker answer, Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }

    public static String normalizeGithubProxy(String value) throws LipException { throw new UnsupportedOperationException(); }

    public static boolean isValidGithubProxy(String value) { throw new UnsupportedOperationException(); }

    public static URI rewriteGithubUrl(String proxy, URI url) { throw new UnsupportedOperationException(); }

    public static boolean isMainlandChina(String timeZone, List<String> locales) { throw new UnsupportedOperationException(); }
}

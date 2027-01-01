package org.levimc.lip;

import java.io.File;
import java.net.URI;
import java.util.List;
import java.util.Map;

import org.levimc.lip.internal.GithubProxyCore;
import org.levimc.lip.internal.Ids;
import org.levimc.lip.internal.RegionCore;
import org.levimc.lip.internal.Versions;
import org.levimc.lip.internal.engine.Engines;
import org.levimc.lip.internal.pkgfile.PackageFileOperations;
import org.levimc.lip.internal.sources.Sources;

/**
 * The SDK of lip (protocol/lip-sdk.3.scd): workspace operations through a {@link Host}, and static functions that need
 * none. It is immutable, holds nothing to release, and may be used for any number of workspaces and from several
 * threads at once.
 */
public final class Lip {
    /** The state file of a workspace, relative to it (protocol/lip-workspace.7.scd, "The .lip directory"). */
    public static final String STATE_FILE_NAME = ".lip/state.json";

    /** The journal of a workspace, relative to it. */
    public static final String JOURNAL_FILE_NAME = ".lip/journal";

    /** The file whose lock is the workspace lock, relative to the workspace. */
    public static final String LOCK_FILE_NAME = ".lip/lock";

    private final Engines engines;

    /** Fails with ERR_PKG_INVALID_ARGUMENT or ERR_PKG_INVALID_GITHUB_PROXY when {@code host} is not valid. */
    public Lip(Host host) throws LipException {
        engines = new Engines(host);
    }

    /** What {@link #install}, or {@link #update} when {@code update}, would do. */
    public List<PlannedPackage> plan(File workspace, List<String> requests, boolean update, Cancel cancel) throws LipException {
        return engines.of(workspace).plan(requests, update, cancel);
    }

    public void install(File workspace, List<String> requests, OperationOptions options, Cancel cancel) throws LipException {
        engines.of(workspace).install(requests, options, cancel);
    }

    public void update(File workspace, List<String> requests, OperationOptions options, Cancel cancel) throws LipException {
        engines.of(workspace).update(requests, options, cancel);
    }

    public void uninstall(File workspace, List<String> requests, OperationOptions options, Cancel cancel) throws LipException {
        engines.of(workspace).uninstall(requests, options, cancel);
    }

    /** Plans a workspace setup without modifying the workspace and without calling {@link Confirmer}. */
    public SetupPlan planSetup(File workspace, SetupRequest request, Cancel cancel) throws LipException {
        return engines.of(workspace).planSetup(request, cancel);
    }

    /**
     * Carries out a workspace setup. The host confirms {@link SetupPlan#leftOut()} from {@link #planSetup} before
     * calling; {@link Confirmer#confirmGame} is called before installing or changing the game.
     */
    public void setup(File workspace, SetupRequest request, OperationOptions options, Cancel cancel) throws LipException {
        engines.of(workspace).setup(request, options, cancel);
    }

    public InstalledList list(File workspace, Cancel cancel) throws LipException {
        return engines.of(workspace).list(cancel);
    }

    public List<InstalledPackage> packages(File workspace, Cancel cancel) throws LipException {
        return engines.of(workspace).packages(cancel);
    }

    /** The game of the workspace; null when it has none. */
    public GameVersion game(File workspace, Cancel cancel) throws LipException {
        return engines.of(workspace).game(cancel);
    }

    /** Whether an interrupted operation needs {@link #recover}. */
    public boolean hasJournal(File workspace, Cancel cancel) throws LipException {
        return engines.of(workspace).hasJournal(cancel);
    }

    public void recover(File workspace, Cancel cancel) throws LipException {
        engines.of(workspace).recover(cancel);
    }

    /** Adopts the unowned content that the {@link AssetHandler} finds; returns the identities adopted. */
    public List<String> adopt(File workspace, Cancel cancel) throws LipException {
        return engines.of(workspace).adopt(cancel);
    }

    /** Reads a local package (protocol/lip-package.7.scd, "Local paths"). */
    public LocalPackage readLocal(File path, Cancel cancel) throws LipException {
        return new LocalPackage(engines.withoutWorkspace().readLocal(path, cancel));
    }

    /** Keeps the archive of {@code pkg} in the workspace; returns that file, the package argument that installs it. */
    public File store(File workspace, LocalPackage pkg, Cancel cancel) throws LipException {
        return engines.of(workspace).store(pkg == null ? null : pkg.content, cancel);
    }

    /** Removes the record of the content package that owns the files below {@code pathPrefix}, leaving the files. */
    public boolean releaseLocalOwner(File workspace, String pathPrefix, Cancel cancel) throws LipException {
        return engines.of(workspace).releaseLocalOwner(pathPrefix, cancel);
    }

    /** Deletes {@link Environment#cacheDir()} with all it holds. */
    public void cacheClean(Cancel cancel) throws LipException {
        engines.withoutWorkspace().cacheClean(cancel);
    }

    /** The bytes of the files of the cache. */
    public long cacheSize(Cancel cancel) throws LipException {
        return engines.withoutWorkspace().cacheSize(cancel);
    }

    /** The refs of the git repository at {@code url} that start with one of {@code prefixes}, with their commits. */
    public Map<String, String> listRefs(URI url, List<String> prefixes, Cancel cancel) throws LipException {
        return engines.listRefs(url, prefixes, cancel);
    }

    public static boolean isValidId(String id) {
        return Ids.isValidId(id);
    }

    public static boolean isValidVariant(String variant) {
        return Ids.isValidVariant(variant);
    }

    /** The key that compares ids ASCII case-insensitively. */
    public static String packageKey(String id) {
        return Ids.packageKey(id);
    }

    public static String identity(String id, String variant) {
        return Ids.identity(id, variant);
    }

    /** The id without a leading {@code levimc.internal/}. */
    public static String displayId(String id) {
        return Ids.displayId(id);
    }

    /** Null when {@code spec} is no remote repository source. */
    public static PackageSpec parseSpec(String spec) {
        return Ids.parseSpec(spec);
    }

    /** Fails with ERR_PKG_INVALID_ARGUMENT for a key that is not valid. */
    public static DependencyKey classifyDependency(String key, String value) throws LipException {
        return Ids.classifyDependency(key, value);
    }

    /** Fails with ERR_PKG_INVALID_ARGUMENT for a link that is not valid (protocol/lip-uri.7.scd). */
    public static DeepLink parseLink(String link) throws LipException {
        return Ids.parseLink(link);
    }

    public static boolean isLink(String argument) {
        return Ids.isLink(argument);
    }

    /** The link of an argument list; null when it has none. */
    public static String linkFromArgs(List<String> arguments) {
        return Ids.linkFromArgs(arguments);
    }

    /** Null when {@code version} is no SemVer version. */
    public static SemVer parseVersion(String version) {
        return Versions.parse(version);
    }

    public static int compareVersions(String a, String b) {
        return Versions.compare(a, b);
    }

    public static boolean isPrerelease(String version) {
        return Versions.isPrerelease(version);
    }

    public static boolean isStable(String version) {
        return Versions.isStable(version);
    }

    public static boolean satisfies(String version, String range) {
        return Versions.satisfies(version, range);
    }

    /** Null when {@code build} is no build of the game (protocol/lip-package.7.scd, "Game versions"). */
    public static GameVersion parseGameVersion(String build) {
        return Versions.parseGame(build);
    }

    public static boolean gamesEqual(String a, String b) {
        return Versions.gamesEqual(a, b);
    }

    /**
     * The directory archive at {@code path}: its regular files, in ordinal order; links and special files are left
     * out. Fails with ERR_PKG_OPERATION_FAILED when it cannot be read.
     */
    public static StreamArchiveReader openDirectory(File path) throws LipException {
        return Sources.directory(path);
    }

    /**
     * The ZIP archive at {@code path}, in entry order; close it when done. Fails with ERR_PKG_OPERATION_FAILED when it
     * cannot be read or is not a valid ZIP archive.
     */
    public static StreamArchiveReader openZip(File path) throws LipException {
        return Sources.zip(path);
    }

    /**
     * Reads a {@code lip.toml}, its templates rendered (protocol/lip.toml.5.scd). Fails with ERR_TOML_PARSE when it is
     * not TOML and ERR_PKG_INVALID_PACKAGE when it is not a package file.
     */
    public static PackageFile parsePackageFile(byte[] text) throws LipException {
        return new PackageFile(PackageFileOperations.parse(text));
    }

    /**
     * The state file of a workspace (protocol/state.json.5.scd); null when it has none. Fails with
     * ERR_PKG_INVALID_STATE when it cannot be read.
     */
    public static StateFile readState(File workspace) throws LipException {
        return StateFile.read(new File(workspace, STATE_FILE_NAME));
    }

    /**
     * lip pkg init (protocol/lip-pkg.1.scd): writes a new {@code lip.toml} in a directory and returns it. Fails with
     * ERR_PKG_INVALID_ARGUMENT when the id is not a package id, and with ERR_PKG_OPERATION_FAILED, writing nothing,
     * when {@code lip.toml} exists or cannot be written.
     */
    public static PackageFile initPackage(File directory, InitOptions options, Cancel cancel) throws LipException {
        return new PackageFile(PackageFileOperations.init(directory, options.id(), cancel));
    }

    /**
     * lip pkg migrate (protocol/lip-compatibility.7.scd, "lip pkg migrate"): replaces the {@code tooth.json} of a
     * directory with a {@code lip.toml} and returns it. What the result needs is asked of {@code answer} before
     * anything is written. Fails with ERR_PKG_INVALID_PACKAGE when {@code tooth.json} is missing or not one that lip
     * reads, and otherwise with ERR_PKG_OPERATION_FAILED.
     */
    public static PackageFile migratePackage(File directory, Asker answer, Cancel cancel) throws LipException {
        return new PackageFile(PackageFileOperations.migrate(directory, answer, cancel));
    }

    /** Fails with ERR_PKG_INVALID_GITHUB_PROXY for an invalid value (protocol/config.toml.5.scd, github_proxy). */
    public static String normalizeGithubProxy(String value) throws LipException {
        return GithubProxyCore.normalize(value);
    }

    public static boolean isValidGithubProxy(String value) {
        return GithubProxyCore.isValid(value);
    }

    /** The URL that a request of {@code url} is sent to through {@code proxy}; null when it is sent directly. */
    public static URI rewriteGithubUrl(String proxy, URI url) {
        return GithubProxyCore.rewrite(proxy, url);
    }

    /** protocol/config.toml.5.scd, "Region". */
    public static boolean isMainlandChina(String timeZone, List<String> locales) {
        return RegionCore.isMainlandChina(timeZone, locales);
    }
}

package org.levimc.lip.engine;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

import org.levimc.lip.Cancel;
import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.catalog.Catalog;
import org.levimc.lip.catalog.Detail;
import org.levimc.lip.catalog.DetailVersion;
import org.levimc.lip.catalog.Entry;
import org.levimc.lip.catalog.Games;
import org.levimc.lip.host.Confirmer;
import org.levimc.lip.host.Reporter;
import org.levimc.lip.internal.SemVerCore;
import org.levimc.lip.internal.SourceChecks;
import org.levimc.lip.internal.VersionsInternal;
import org.levimc.lip.internal.catalog.CatalogWire;
import org.levimc.lip.internal.toml.TextFormats;
import org.levimc.lip.versions.GameVersion;
import org.levimc.lip.versions.Versions;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Collections;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.TreeMap;

/**
 * Package-private implementation of {@link Engine#planSetup} and {@link Engine#setup}
 * (prot/lip-setup.1.scd; prot/lip-sdk.3.scd, "Workspace setup").
 */
final class SetupRunner {
    private static final String LEVILAMINA_CATALOG_URL =
            "https://levimc.org/api/v5/mods/github.com/LiteLDev/LeviLamina/index.json";

    private SetupRunner() {
    }

    static SetupPlan run(Engine engine, SetupRequest request, OperationOptions options, Cancel cancel, boolean planOnly)
            throws LipException {
        if (cancel != null) cancel.check();
        if (request == null) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT, "SetupRequest is required");
        }
        OperationOptions opts = options == null ? new OperationOptions(planOnly, false, false) : options;
        boolean dryRun = planOnly || opts.dryRun();
        Reporter listener = engine.currentReporter();

        String side = engine.side();
        String build = normalizeBuild(side, request.build());
        if ("linux".equals(build) && request.loader()) {
            throw new LipException(ErrorCodes.ERR_LL_NO_COMPATIBLE_VERSION,
                    "LeviLamina has no Linux build, so the Linux server cannot have it.");
        }
        String reqGame = request.game() == null ? "" : request.game().trim();
        if (!reqGame.isEmpty() && SemVerCore.parse(reqGame) == null && Versions.parseGame(reqGame) == null) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT,
                    "'" + reqGame + "' is not a valid game version");
        }
        String reqLoaderVer = request.loaderVersion() == null ? "" : request.loaderVersion().trim();
        if (!request.loader() && !reqLoaderVer.isEmpty()) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT,
                    "loaderVersion cannot be set when loader is false");
        }
        if (!reqLoaderVer.isEmpty() && SemVerCore.parse(reqLoaderVer) == null) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT,
                    "'" + reqLoaderVer + "' is not a valid loader version");
        }

        String proxy = engine.config().githubProxy();
        Http http = new Http(engine.httpClient(), engine.config().cacheDir(),
                proxy != null ? proxy : engine.defaultGithubProxy(), cancel, listener);

        Journal journal = dryRun ? null : Journal.lock(engine.workspaceRoot(), Journal.outsideRoots(engine.layout()));
        try {
            if (Journal.exists(engine.workspaceRoot())) {
                if (journal != null) journal.recover(listener);
                else listener.warning("An operation on this workspace was interrupted; the dry run plans with the workspace as it is");
            }
            StateFile old = engine.loadState(new Git(http));
            boolean migrated = old != null && !new File(engine.workspaceRoot(), StateFile.PATH).exists();
            if (old == null) old = new StateFile(side, engine.devicePlatform(), Collections.<StateFile.Pkg>emptyList());
            if (!old.side.equals(side)) {
                throw new PackageException(PackageException.Kind.ENV_MISMATCH, null, "The state file " + StateFile.PATH
                        + " records the side \"" + old.side + "\" in its \"side\" field, but this is a " + side
                        + " workspace (\"" + side + "\").");
            }

            // 1. Read offered game builds for B, sorted highest version to lowest.
            List<String> builds = Engine.gameBuilds(http, side, old.platform, build);
            Map<String, String> offered = new TreeMap<>((a, b) -> SemVerCore.parse(b).compareTo(SemVerCore.parse(a)));
            for (String b : builds) {
                for (String v : Virtual.versionsOf(b)) {
                    if (!offered.containsKey(v)) offered.put(v, b);
                }
            }

            GameVersion current = engine.installedGameVersion(cancel);
            String currentGameStr = Engine.gameVersionString(current);

            // 2. Choose target game G and loader version V per lip-setup(1).
            String targetGame;
            String targetLoaderVersion = null;
            try (Resolver probe = new Resolver(side, old.platform, http, currentGameStr)) {
                probe.curseForge = engine.curseForgeReader();
                probe.gameInstallable = true;
                probe.gameHint = build;
                probe.roleVariants = engine.isLegacyRoleVariants() && Manifest.SIDE_CLIENT.equals(side);

                if (reqGame.isEmpty()) {
                    if (!request.loader()) {
                        targetGame = firstStableGame(offered);
                        if (targetGame == null) {
                            throw new LipException(ErrorCodes.ERR_PKG_GAME_VERSION_UNSUPPORTED,
                                    "No game version found for build '" + build + "'");
                        }
                    } else if (!reqLoaderVer.isEmpty()) {
                        Resolver.Candidate loaderCand = resolveLoaderCandidate(probe, reqLoaderVer);
                        String gameRange = loaderGameRange(loaderCand);
                        if (gameRange == null) {
                            throw new LipException(ErrorCodes.ERR_PKG_GAME_VERSION_UNSUPPORTED,
                                    "LeviLamina " + reqLoaderVer + " does not declare a game dependency");
                        }
                        targetGame = firstMatchingGame(offered, gameRange);
                        if (targetGame == null) {
                            throw new LipException(ErrorCodes.ERR_PKG_GAME_VERSION_UNSUPPORTED,
                                    "No game version for build '" + build + "' satisfies LeviLamina "
                                            + reqLoaderVer + " (" + gameRange + ")");
                        }
                        targetLoaderVersion = loaderCand.version();
                    } else {
                        String[] pair = chooseNewestLoaderAndGame(http, probe, offered, side, build);
                        targetGame = pair[0];
                        targetLoaderVersion = pair[1];
                    }
                } else {
                    targetGame = matchOfferedGame(offered, reqGame);
                    if (targetGame == null) {
                        throw new LipException(ErrorCodes.ERR_PKG_GAME_VERSION_UNSUPPORTED,
                                "Game version '" + reqGame + "' is not available for build '" + build + "'");
                    }
                    if (request.loader()) {
                        if (reqLoaderVer.isEmpty()) {
                            targetLoaderVersion = chooseLoaderForGame(http, targetGame, offered.get(targetGame), side);
                        } else {
                            targetLoaderVersion = reqLoaderVer;
                        }
                        Resolver.Candidate loaderCand = resolveLoaderCandidate(probe, targetLoaderVersion);
                        if (!loaderFitsGame(loaderCand, targetGame)) {
                            throw new LipException(ErrorCodes.ERR_LL_VERSION_UNSUPPORTED,
                                    "LeviLamina " + targetLoaderVersion + " does not support game " + targetGame);
                        }
                        targetLoaderVersion = loaderCand.version();
                    }
                }
            }

            String targetGameBuild = offered.get(targetGame);
            String targetPrecise = targetGameBuild != null ? Virtual.version(targetGameBuild) : targetGame;
            if (targetPrecise == null) targetPrecise = targetGame;

            // 3. Solve with target game G, build B, loader V, extraRequests, and kept packages.
            try (Resolver r = new Resolver(side, old.platform, http, targetPrecise)) {
                r.curseForge = engine.curseForgeReader();
                r.gameInstallable = false; // target game is fixed to (targetGame, build)
                r.gameHint = build;
                r.roleVariants = engine.isLegacyRoleVariants() && Manifest.SIDE_CLIENT.equals(side);

                List<Resolver.Request> setupReqs = new ArrayList<>();
                if (targetLoaderVersion != null) {
                    setupReqs.add(new Resolver.Request(
                            Source.parse(SourceChecks.LEVILAMINA + "@" + targetLoaderVersion),
                            null, true, false, false, null));
                }

                List<Resolver.Request> extraReqs = new ArrayList<>();
                Set<String> extraKeys = new HashSet<>();
                for (String arg : request.extraRequests()) {
                    Source s = Source.parse(Source.expandBare(arg));
                    if (Virtual.is(s)) {
                        throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT,
                                "extraRequests must not name the game: " + arg);
                    }
                    String identity = s.kind == Source.Kind.REPO ? s.identity(s.location) : firstIdentity(r, s);
                    String k = Resolver.key(identity);
                    if (!extraKeys.add(k)) {
                        throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT,
                                "Two extra requests name " + identity);
                    }
                    extraReqs.add(new Resolver.Request(s, null, true, false, false, null));
                }

                List<StateFile.Pkg> kept = new ArrayList<>();
                for (StateFile.Pkg p : old.packages) {
                    if (!p.explicit) continue;
                    if (SourceChecks.asciiEqualsIgnoreCase(p.manifest.id, SourceChecks.LEVILAMINA)) continue;
                    if (extraKeys.contains(Resolver.key(p.identity()))) continue;
                    kept.add(p);
                }

                List<Resolver.Candidate> installed = new ArrayList<>();
                for (StateFile.Pkg p : old.packages) installed.add(r.installed(p));

                List<String> leftOut = new ArrayList<>();
                List<Resolver.Member> members;
                try {
                    List<Resolver.Request> all = new ArrayList<>(setupReqs);
                    all.addAll(extraReqs);
                    for (StateFile.Pkg p : kept) {
                        all.add(new Resolver.Request(Source.parse(p.ref), null, true, false, true, null));
                    }
                    members = r.solve(all, installed);
                    requireNoLoader(members, request.loader());
                } catch (PackageException firstFailure) {
                    // Check each kept package individually with setupReqs alone (allowing version change).
                    List<StateFile.Pkg> compatibleKept = new ArrayList<>();
                    for (StateFile.Pkg p : kept) {
                        try {
                            List<Resolver.Request> solo = new ArrayList<>(setupReqs);
                            Source src = Source.parse(p.ref);
                            solo.add(new Resolver.Request(src, null, true, src.kind == Source.Kind.REPO, false, null));
                            List<Resolver.Member> soloMembers = r.solve(solo, installed);
                            requireNoLoader(soloMembers, request.loader());
                            compatibleKept.add(p);
                        } catch (PackageException incompatible) {
                            leftOut.add(p.identity());
                        }
                    }
                    List<Resolver.Request> combined = new ArrayList<>(setupReqs);
                    combined.addAll(extraReqs);
                    for (StateFile.Pkg p : compatibleKept) {
                        Source src = Source.parse(p.ref);
                        combined.add(new Resolver.Request(src, null, true, src.kind == Source.Kind.REPO, true, null));
                    }
                    members = r.solve(combined, installed);
                    requireNoLoader(members, request.loader());
                }

                // 4. Compute diff & whether the game changes.
                Map<String, StateFile.Pkg> byKey = new HashMap<>();
                for (StateFile.Pkg p : old.packages) byKey.put(Resolver.key(p.identity()), p);
                Set<String> keptKeys = new HashSet<>();
                for (Resolver.Member m : members) {
                    String key = Resolver.key(m.candidate.identity);
                    StateFile.Pkg o = byKey.get(key);
                    if (o != null && m.candidate.sameAs(o)) keptKeys.add(key);
                }
                Engine.keepOverriders(old, keptKeys);
                List<Resolver.Member> added = new ArrayList<>();
                Engine.Plan plan = new Engine.Plan();

                String currentHint = current != null && !current.buildHint().isEmpty()
                        ? current.buildHint()
                        : (old.game != null ? old.game.buildHint : "");
                boolean sameHint = build.equals(currentHint) || (build.isEmpty() && currentHint.isEmpty());
                boolean sameGame = current != null && sameHint
                        && (targetGame.equals(current.release()) || targetGame.equals(current.patch())
                        || (targetGameBuild != null && Versions.gamesEqual(current.build(), targetGameBuild)));
                if (!sameGame) {
                    plan.game = targetPrecise;
                    plan.gameBuild = targetGameBuild;
                    plan.gameBuildHint = build;
                }

                for (Resolver.Member m : members) {
                    String key = Resolver.key(m.candidate.identity);
                    StateFile.Pkg o = byKey.get(key);
                    if (!keptKeys.contains(key)) {
                        added.add(m);
                        continue;
                    }
                    if (m.explicit && !o.explicit) plan.markExplicit().add(o.identity());
                    if (!m.explicit && o.explicit) plan.unmarkExplicit().add(o.identity());
                }
                List<StateFile.Pkg> removed = new ArrayList<>();
                for (StateFile.Pkg p : old.packages) {
                    if (!keptKeys.contains(Resolver.key(p.identity()))) removed.add(0, p);
                }

                if (dryRun) {
                    Engine.dryRunPlan(old, members, added, removed, plan, listener);
                    Engine.plannedPackages(plan, old, added, currentGameStr, r);
                    return new SetupPlan(plan.packages(), leftOut);
                }

                // 5. Confirm game installation BEFORE changing anything.
                if (plan.game != null) {
                    if (engine.gameProvider() == null) {
                        throw new LipException(ErrorCodes.ERR_PKG_GAME_VERSION_UNSUPPORTED,
                                "Cannot install game " + plan.game + ": no GameProvider is configured");
                    }
                    Confirmer confirmer = engine.currentConfirmer();
                    if (!confirmer.confirmGame(current, Engine.wantedGame(plan), cancel)) {
                        throw new LipException(ErrorCodes.ERR_PKG_GAME_VERSION_UNSUPPORTED,
                                "The game " + plan.game + " was not installed: the user declined");
                    }
                }

                // 6. Plan files and confirm hooks.
                Map<String, Set<String>> overridable = Engine.overridable(members);
                Workspace planned = new Workspace(engine.workspaceRoot(), old.packages, null, false,
                        cancel, listener, engine.layout(), engine.config().cacheDir());
                planned.overridable(overridable);
                Map<String, List<String>> files = Engine.steps(planned, r, removed, added, Collections.<String>emptySet());
                PackageException.checkCancel(cancel);
                Engine.HookAnswer hooks = Engine.confirmHooks(opts.ignoreScripts(), r, removed, added, byKey,
                        engine.currentConfirmer(), engine.commandRunner() != null, listener, cancel);
                PackageException.checkCancel(cancel);

                // 7. Install game before package transaction (stays if package transaction fails).
                if (plan.game != null) {
                    engine.installGame(plan, cancel, listener);
                    if (plan.gameBuild != null) {
                        old = old.with(new StateFile.Game(plan.gameBuild,
                                Engine.recordedHint(old.side, old.platform, plan.gameBuildHint)));
                        try {
                            TextFormats.writeAtomically(new File(engine.workspaceRoot(), StateFile.PATH), old.toJson());
                        } catch (IOException e) {
                            throw Journal.io("Cannot write the state file", e);
                        }
                    }
                }

                // 8. Execute package changes in one atomic transaction.
                if (!removed.isEmpty() || !added.isEmpty()) {
                    journal.begin();
                    StateFile next;
                    try {
                        Workspace w = new Workspace(engine.workspaceRoot(), old.packages, journal,
                                !opts.ignoreScripts(), cancel, listener, engine.layout(), engine.config().cacheDir());
                        w.commandRunner(engine.commandRunner());
                        w.skipHooks(hooks.skipInstall, hooks.skipUninstall);
                        w.overridable(overridable);
                        files = Engine.steps(w, r, removed, added, Collections.<String>emptySet());
                        next = Engine.newState(old, members, byKey, files, w, plan, hooks, r);
                        journal.commit(next.toJson());
                    } catch (PackageException | RuntimeException e) {
                        try {
                            journal.undo();
                            Workspace.pruneOverrides(engine.workspaceRoot(), old, listener);
                        } catch (PackageException u) {
                            e.addSuppressed(u);
                        }
                        throw e;
                    }
                    Workspace.pruneOverrides(engine.workspaceRoot(), next, listener);
                } else {
                    try {
                        TextFormats.writeAtomically(new File(engine.workspaceRoot(), StateFile.PATH),
                                Engine.newState(old, members, byKey, files, planned, plan, hooks, r).toJson());
                    } catch (IOException e) {
                        throw Journal.io("Cannot write the state file", e);
                    }
                }
                Engine.plannedPackages(plan, old, added, currentGameStr, r);
                if (migrated) new File(engine.workspaceRoot(), Engine.TOOTH_LOCK).delete();
                engine.pruneLocalStore(listener);
                return new SetupPlan(plan.packages(), leftOut);
            }
        } finally {
            if (journal != null) journal.close();
        }
    }

    private static String normalizeBuild(String side, String build) throws LipException {
        String b = build == null ? "" : build.trim();
        if (Manifest.SIDE_SERVER.equals(side)) {
            if (b.isEmpty()) return "windows";
            if ("windows".equals(b) || "linux".equals(b)) return b;
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT,
                    "invalid build '" + b + "': must be 'windows' or 'linux'");
        }
        if (!b.isEmpty()) {
            throw new LipException(ErrorCodes.ERR_PKG_INVALID_ARGUMENT,
                    "client setup does not take a build hint: '" + b + "'");
        }
        return "";
    }

    private static String firstStableGame(Map<String, String> offered) {
        for (String v : offered.keySet()) {
            SemVerCore sv = SemVerCore.parse(v);
            if (sv != null && !sv.isPrerelease()) return v;
        }
        return null;
    }

    private static String firstMatchingGame(Map<String, String> offered, String range) {
        for (String v : offered.keySet()) {
            if (Virtual.satisfies(v, range)) return v;
        }
        return null;
    }

    private static String matchOfferedGame(Map<String, String> offered, String requested) {
        if (offered.containsKey(requested)) return requested;
        GameVersion g = Versions.parseGame(requested);
        if (g != null) {
            if (g.patch() != null && offered.containsKey(g.patch())) return g.patch();
            if (offered.containsKey(g.release())) return g.release();
        }
        return null;
    }

    private static Resolver.Candidate resolveLoaderCandidate(Resolver r, String version) throws LipException {
        Source src = Source.parse(SourceChecks.LEVILAMINA + "@" + version);
        Resolver.Candidates cs = r.resolve(src, null, false);
        Resolver.Candidate c = cs.get(0);
        if (c == null) {
            throw new LipException(ErrorCodes.ERR_PKG_VERSION_NOT_FOUND,
                    "LeviLamina " + version + " was not found");
        }
        return c;
    }

    private static String loaderGameRange(Resolver.Candidate cand) {
        if (cand == null || cand.entry == null) return null;
        for (Map.Entry<String, String> e : cand.entry.deps.entrySet()) {
            if (SourceChecks.isGameDependencyKey(e.getKey())) return e.getValue();
        }
        return null;
    }

    private static boolean loaderFitsGame(Resolver.Candidate cand, String gameVersion) {
        String range = loaderGameRange(cand);
        return range != null && Virtual.satisfies(gameVersion, range);
    }

    private static Detail fetchLeviLaminaDetail(Http http) throws LipException {
        try {
            byte[] body = http.getOrNull(LEVILAMINA_CATALOG_URL);
            if (body == null) {
                throw new LipException(ErrorCodes.ERR_FETCH_LL_DB,
                        "Cannot read LeviLamina from the catalogue (" + LEVILAMINA_CATALOG_URL + ")");
            }
            CatalogWire.DetailDoc doc = CatalogWire.GSON.fromJson(
                    new String(body, StandardCharsets.UTF_8), CatalogWire.DetailDoc.class);
            if (doc == null) {
                throw new LipException(ErrorCodes.ERR_FETCH_LL_DB, "Empty LeviLamina catalogue file");
            }
            return toDetail(doc);
        } catch (PackageException e) {
            if (e.kind == PackageException.Kind.CANCELLED || e.kind == PackageException.Kind.TIMEOUT) throw e;
            throw new LipException(ErrorCodes.ERR_FETCH_LL_DB, e.getMessage(), e);
        } catch (RuntimeException e) {
            throw new LipException(ErrorCodes.ERR_FETCH_LL_DB, "Invalid LeviLamina catalogue file: " + e.getMessage(), e);
        }
    }

    private static Detail toDetail(CatalogWire.DetailDoc d) {
        List<DetailVersion> versions = new ArrayList<>();
        for (CatalogWire.VersionDoc v : CatalogWire.list(d.versions)) {
            if (v == null) continue;
            Map<String, List<Entry>> vars = null;
            if (v.variants != null) {
                vars = new LinkedHashMap<>();
                for (Map.Entry<String, List<CatalogWire.EntryDoc>> ve : v.variants.entrySet()) {
                    List<Entry> es = new ArrayList<>();
                    for (CatalogWire.EntryDoc ed : CatalogWire.list(ve.getValue())) {
                        if (ed != null) es.add(new Entry(ed.side, ed.platform, ed.deps));
                    }
                    vars.put(ve.getKey(), es);
                }
            }
            Games g = v.games == null ? null : new Games(v.games.server, v.games.client);
            List<String> builds = v.builds == null ? Collections.<String>emptyList() : CatalogWire.list(v.builds.client);
            versions.add(new DetailVersion(v.version, v.format, v.released, vars, g, builds));
        }
        return new Detail(d.id, d.name, d.description, d.owner, d.url, d.repository, d.license,
                d.tags, d.side, d.platform, Collections.<String, String>emptyMap(), 0, null,
                d.updated, d.created, 0, d.kinds, null, null, null, versions, null);
    }

    private static String chooseLoaderForGame(Http http, String targetGame, String targetBuild, String side)
            throws LipException {
        Detail detail = fetchLeviLaminaDetail(http);
        GameVersion gv = Versions.parseGame(targetBuild != null ? targetBuild : targetGame);
        List<DetailVersion> ordered = orderedDetailVersions(detail);
        for (DetailVersion dv : ordered) {
            if (detailVersionFits(dv, gv, side)) return dv.version();
        }
        throw new LipException(ErrorCodes.ERR_LL_NO_COMPATIBLE_VERSION,
                "No version of LeviLamina in the catalogue supports game " + targetGame);
    }

    private static String[] chooseNewestLoaderAndGame(Http http, Resolver probe, Map<String, String> offered,
            String side, String build) throws LipException {
        Detail detail = fetchLeviLaminaDetail(http);
        List<DetailVersion> ordered = orderedDetailVersions(detail);
        // Check git version tags of LeviLamina per lip-setup(1): "that are versions of the package, its version tags".
        Set<String> availableTags = readLoaderTags(http);
        for (DetailVersion dv : ordered) {
            if (availableTags != null && !availableTags.contains(dv.version())) continue;
            for (Map.Entry<String, String> ge : offered.entrySet()) {
                GameVersion gv = Versions.parseGame(ge.getValue());
                if (detailVersionFits(dv, gv, side)) {
                    return new String[] {ge.getKey(), dv.version()};
                }
            }
        }
        throw new LipException(ErrorCodes.ERR_LL_NO_COMPATIBLE_VERSION,
                "No version of LeviLamina in the catalogue supports any available game of build '" + build + "'");
    }

    private static Set<String> readLoaderTags(Http http) throws LipException {
        try {
            Git git = new Git(http);
            Set<String> tags = new HashSet<>();
            for (Git.Ref ref : git.lsRefs(SourceChecks.LEVILAMINA, Collections.singletonList("refs/tags/v"))) {
                if (ref.name.startsWith("refs/tags/v")) {
                    String ver = ref.name.substring("refs/tags/v".length());
                    if (SemVerCore.parse(ver) != null) tags.add(ver);
                }
            }
            return tags;
        } catch (PackageException e) {
            if (e.kind == PackageException.Kind.CANCELLED || e.kind == PackageException.Kind.TIMEOUT) throw e;
            throw new LipException(ErrorCodes.ERR_FETCH_LL_DB,
                    "Cannot read version tags of LeviLamina: " + e.getMessage(), e);
        }
    }

    private static List<DetailVersion> orderedDetailVersions(Detail detail) {
        List<DetailVersion> stable = new ArrayList<>();
        List<DetailVersion> pre = new ArrayList<>();
        for (DetailVersion dv : detail.versions()) {
            if (dv == null || SemVerCore.parse(dv.version()) == null) continue;
            if (Versions.isStable(dv.version())) stable.add(dv);
            else pre.add(dv);
        }
        List<DetailVersion> out = new ArrayList<>(stable.size() + pre.size());
        out.addAll(stable);
        out.addAll(pre);
        return out;
    }

    private static boolean detailVersionFits(DetailVersion dv, GameVersion gv, String side) {
        if (gv == null) return false;
        if (Manifest.SIDE_SERVER.equals(side)) {
            return Catalog.fits(dv, "", gv, null);
        }
        // Client: check clientBuilds or games.client or client entries.
        for (String b : dv.clientBuilds()) {
            if (Versions.gamesEqual(b, gv.build()) || Versions.gamesEqual(b, gv.release())) return true;
        }
        if (dv.games() != null && dv.games().client() != null) {
            return dv.games().client().contains(gv.release());
        }
        return false;
    }

    private static void requireNoLoader(List<Resolver.Member> members, boolean hasLoader) throws PackageException {
        if (hasLoader) return;
        for (Resolver.Member m : members) {
            if (SourceChecks.asciiEqualsIgnoreCase(m.candidate.manifest.id, SourceChecks.LEVILAMINA)) {
                throw new PackageException(PackageException.Kind.UNSATISFIABLE, m.candidate.identity,
                        "The packages need " + m.candidate.identity + ", but the setup has no loader");
            }
        }
    }

    private static String firstIdentity(Resolver r, Source s) throws PackageException {
        Resolver.Candidates cs = r.resolve(s, null, false);
        Resolver.Candidate c = cs.get(0);
        if (c == null) throw cs.none();
        return c.identity;
    }
}

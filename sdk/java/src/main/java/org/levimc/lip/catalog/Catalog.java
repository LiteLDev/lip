package org.levimc.lip.catalog;

import java.net.URI;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collection;
import java.util.Collections;
import java.util.Comparator;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

import org.levimc.lip.ErrorCodes;
import org.levimc.lip.LipException;
import org.levimc.lip.host.Host;
import org.levimc.lip.ids.DependencyKey;
import org.levimc.lip.ids.Ids;
import org.levimc.lip.internal.LegacyVariantsCore;
import org.levimc.lip.internal.SemVerCore;
import org.levimc.lip.internal.SourceChecks;
import org.levimc.lip.internal.VersionsInternal;
import org.levimc.lip.versions.GameVersion;
import org.levimc.lip.versions.Versions;

/** Operations and constants of the module {@code catalog} (prot/lip-sdk.3.scd, "catalog"; prot/lip-catalog.7.scd). */
public final class Catalog {
    public static final List<String> SORTS = Collections.unmodifiableList(
            Arrays.asList("relevance", "popularity", "updated", "newest"));

    public static final List<FeaturedTag> FEATURED_TAGS = Collections.unmodifiableList(Arrays.asList(
            featured("library", "Library / API", "前置库 / API", "前置庫 / API",
                    "api", "modapi", "nativeapi", "event", "export", "form", "pland:library"),
            featured("utility", "Utility", "实用工具", "實用工具",
                    "tools", "essential", "inventory", "waila", "info-display", "tooltip", "recipe-viewer", "item-list"),
            featured("management", "Server management", "服务器管理", "伺服器管理",
                    "backup", "ban", "whitelist", "login", "command", "land", "checkbag"),
            featured("game-mechanics", "Game mechanics", "游戏机制", "遊戲機制", "gameplay", "vanilla-plus", "achievement"),
            featured("adventure", "Content & adventure", "内容与冒险", "內容與冒險", "worldgen", "terrain", "biome"),
            featured("visual", "Visual & HUD", "视觉与界面", "視覺與介面", "hud", "sidebar", "shader", "replay", "recording"),
            featured("economy", "Economy", "经济", "經濟", "money"),
            featured("teleport", "Teleport", "传送", "傳送", "tp", "waystones"),
            featured("anticheat", "Anti-cheat", "反作弊", "反作弊", "antixray"),
            featured("optimization", "Optimization", "性能优化", "效能優化", "performance", "cleaner"),
            featured("bugfix", "Bug fixes", "错误修复", "錯誤修復", "fix"),
            featured("technology", "Technical & redstone", "技术与红石", "技術與紅石", "redstone", "piston", "automation"),
            featured("protocol", "Protocol & multi-version", "协议与多版本", "協議與多版本", "multiversion")));

    private static final Map<String, FeaturedTag> FEATURED_BY_TAG = new HashMap<>();
    static final List<String> LICENSE_FAMILIES = Collections.unmodifiableList(
            Arrays.asList("permissive", "weak-copyleft", "copyleft", "other", "none"));
    private static final Map<String, Pattern> FAMILY_PATTERNS = new LinkedHashMap<>();
    private static final Set<String> HIDDEN_TAGS = new HashSet<>(Arrays.asList(
            "levilamina", "ll", "mod", "plugin", "native", "client", "server", "minecraft-bedrock"));
    private static final Set<String> HIDDEN_PACKAGES = new HashSet<>(Arrays.asList(
            "levilamina", "levilamina-loc", "crashlogger"));
    private static final Pattern LL_FILTER = Pattern.compile(
            "(\\d+\\.\\d+\\.\\d+(?:-[0-9A-Za-z-]+(?:\\.[0-9A-Za-z-]+)*)?)");
    static final Comparator<String> TEXT_ORDER =
            String.CASE_INSENSITIVE_ORDER.thenComparing(Comparator.reverseOrder());

    static {
        for (FeaturedTag f : FEATURED_TAGS) {
            FEATURED_BY_TAG.put(f.id(), f);
            for (String a : f.aliases()) FEATURED_BY_TAG.put(a, f);
        }
        FAMILY_PATTERNS.put("permissive", Pattern.compile("^(?:MIT|APACHE-2\\.0|BSD-.+|ISC|ZLIB|CC0-1\\.0|UNLICENSE|0BSD)$"));
        FAMILY_PATTERNS.put("weak-copyleft", Pattern.compile("^(?:LGPL-.+|MPL-2\\.0|EPL-2\\.0)$"));
        FAMILY_PATTERNS.put("copyleft", Pattern.compile("^(?:A?GPL-.+)$"));
    }

    private Catalog() {
    }

    private static FeaturedTag featured(String id, String en, String zhHans, String zhHant, String... aliases) {
        Map<String, String> labels = new LinkedHashMap<>();
        labels.put("en", en);
        labels.put("zh-Hans", zhHans);
        labels.put("zh-Hant", zhHant);
        return new FeaturedTag(id, Arrays.asList(aliases), labels);
    }

    public static CatalogClient open(CatalogOptions options, Host host) {
        if (options == null) throw new NullPointerException("options");
        if (host == null) throw new NullPointerException("host");
        URI base = options.baseUrl() != null ? options.baseUrl() : URI.create(CatalogClient.DEFAULT_BASE_URL);
        String side = options.side().isEmpty() ? "client" : options.side();
        String platform = options.platform().isEmpty() ? host.environment().platform() : options.platform();
        int maxAge = options.maxAge() > 0 ? options.maxAge() : CatalogClient.DEFAULT_MAX_AGE;
        return new CatalogClient(base, side, platform, maxAge, host);
    }

    public static List<Package> search(List<Package> packages, Query query) {
        Query q = query == null ? new Query(null, null, null, null, null, null, null, null, null, null) : query;
        List<Package> listed = new ArrayList<>();
        if (packages != null) {
            for (Package p : packages) {
                if (p != null && !hiddenPackage(p)) listed.add(p);
            }
        }
        Map<String, Integer> scores = textScores(listed, q.text());
        List<Package> out = new ArrayList<>();
        for (Package p : listed) {
            if ((scores == null || scores.containsKey(p.identifier())) && matchesFilters(p, q)) {
                out.add(p);
            }
        }
        String sort = SORTS.contains(q.sort()) ? q.sort() : "relevance";
        sortPackages(out, sort, scores);
        return Collections.unmodifiableList(out);
    }

    public static Facets facets(List<Package> packages) {
        Set<String> cats = new LinkedHashSet<>();
        Set<String> gv = new LinkedHashSet<>();
        List<String> tags = new ArrayList<>();
        List<String> licenses = new ArrayList<>();
        List<String> deps = new ArrayList<>();
        List<String> authors = new ArrayList<>();
        if (packages != null) {
            for (Package p : packages) {
                if (p == null || hiddenPackage(p)) continue;
                cats.addAll(categories(p));
                if (p.games() != null) {
                    if (p.games().client() != null) gv.addAll(p.games().client());
                    if (p.games().server() != null) gv.addAll(p.games().server());
                }
                tags.addAll(tagKeys(p.tags()));
                licenses.add(p.license() == null ? "" : p.license());
                deps.addAll(p.deps().keySet());
                if (!p.owner().isEmpty()) authors.add(p.owner());
            }
        }
        List<String> orderedCats = new ArrayList<>();
        for (String c : Arrays.asList("mod", "modpack", "addon", "world", "library")) {
            if (cats.contains(c)) orderedCats.add(c);
        }
        List<String> games = new ArrayList<>(gv);
        games.sort((a, b) -> VersionsInternal.compareVersions(b, a));
        List<String> countedTags = byFrequency(tags);
        List<String> orderedTags = new ArrayList<>();
        for (FeaturedTag f : FEATURED_TAGS) if (countedTags.contains(f.id())) orderedTags.add(f.id());
        for (String t : countedTags) if (!FEATURED_BY_TAG.containsKey(t)) orderedTags.add(t);
        List<LicenseFacet> licFacets = new ArrayList<>();
        for (String fam : LICENSE_FAMILIES) {
            List<String> ids = new ArrayList<>();
            boolean found = false;
            for (String l : licenses) {
                if (!licenseFamily(l).equals(fam)) continue;
                found = true;
                if (!l.isEmpty()) ids.add(l);
            }
            if (found) licFacets.add(new LicenseFacet(fam, byFrequency(ids)));
        }
        return new Facets(orderedCats, games, orderedTags, licFacets, byFrequency(deps), byFrequency(authors));
    }

    public static List<String> categories(Package pkg) {
        if (pkg == null) return Collections.emptyList();
        if (!pkg.kinds().isEmpty()) return pkg.kinds();
        return Collections.singletonList(pkg.modpack() ? "modpack" : "mod");
    }

    public static String licenseFamily(String license) {
        if (license == null || license.isEmpty()) return "none";
        String id = license.toUpperCase(Locale.ROOT);
        for (Map.Entry<String, Pattern> e : FAMILY_PATTERNS.entrySet()) {
            if (e.getValue().matcher(id).matches()) return e.getKey();
        }
        return "other";
    }

    public static List<String> offeredVariants(DetailVersion version, String side, String platform) {
        if (version == null) return Collections.emptyList();
        if ("server".equals(side)) {
            if (version.variants() == null) return Collections.singletonList("");
            List<String> out = new ArrayList<>();
            boolean format4 = version.format() != null && version.format() == 4;
            for (Map.Entry<String, List<Entry>> e : version.variants().entrySet()) {
                String name = e.getKey();
                if (name == null || out.contains(name)) continue;
                if (!format4 && legacyClientBase(name) != null) continue;
                for (Entry entry : e.getValue()) {
                    if (entry != null && "server".equals(entry.side())
                            && (platform == null || platform.isEmpty() || entry.platform().isEmpty()
                            || SourceChecks.asciiEqualsIgnoreCase(entry.platform(), platform))) {
                        if (name.isEmpty()) out.add(0, name);
                        else out.add(name);
                        break;
                    }
                }
            }
            return Collections.unmodifiableList(out);
        }
        if ("client".equals(side)) {
            if (version.variants() == null) return Collections.emptyList();
            List<String> out = new ArrayList<>();
            for (Map.Entry<String, List<Entry>> e : version.variants().entrySet()) {
                String name = e.getKey();
                if (name == null || out.contains(name)) continue;
                for (Entry entry : e.getValue()) {
                    if (entry != null && "client".equals(entry.side())
                            && selectsClientPlatform(entry.platform(), platform)) {
                        out.add(name);
                        break;
                    }
                }
            }
            out.sort(Catalog::compareVariantNames);
            return Collections.unmodifiableList(out);
        }
        return Collections.emptyList();
    }

    public static String installVariant(Detail detail, String version, String variant) {
        String v = variant == null ? "" : variant;
        String want = VersionsInternal.normalizeSemverInput(version);
        if (legacyClientBase(v) != null || detail == null || want.isEmpty()) return v;
        String legacy = LegacyVariantsCore.legacy(v);
        for (DetailVersion x : detail.versions()) {
            if (x == null || !VersionsInternal.normalizeSemverInput(x.version()).equalsIgnoreCase(want)) continue;
            if (x.format() != null && x.format() == 4) return v;
            if (x.variants() != null && x.variants().containsKey(legacy)) return v;
            return legacy;
        }
        return v;
    }

    public static String legacyClientBase(String variant) {
        return LegacyVariantsCore.base(variant);
    }

    public static boolean fits(DetailVersion version, String variant, GameVersion game, String loader) {
        if (version == null || variant == null || !offeredVariants(version, "server", null).contains(variant)) {
            return false;
        }
        List<String> games = version.games() == null ? null : version.games().server();
        if (games != null && !inGameReleaseList(games, game)) return false;
        if (version.variants() == null) return true;
        List<Entry> entries = version.variants().get(variant);
        if (entries == null) return false;
        for (Entry entry : entries) {
            if (entry == null || !"server".equals(entry.side())) continue;
            if (!entry.platform().isEmpty() && !SourceChecks.asciiEqualsIgnoreCase(entry.platform(), "win-x64")) {
                continue;
            }
            boolean ok = true;
            for (Map.Entry<String, String> dep : entry.deps().entrySet()) {
                DependencyKey k;
                try {
                    k = Ids.classifyDependency(dep.getKey(), dep.getValue());
                } catch (LipException invalid) {
                    continue;
                }
                if ("normal".equals(k.kind()) && SourceChecks.asciiEqualsIgnoreCase(k.id(), SourceChecks.LEVILAMINA)) {
                    ok = rangeContainsOrInvalid(dep.getValue(), loader);
                } else if ("virtual".equals(k.kind()) && games == null) {
                    ok = gameRangeContainsOrInvalid(dep.getValue(), game);
                }
                if (!ok) break;
            }
            if (ok) return true;
        }
        return false;
    }

    public static boolean runsOn(DetailVersion version, String variant, GameVersion game, LoaderList loaders) {
        if (version == null || variant == null || game == null) return false;
        List<String> catalogGames = version.games() == null ? null : version.games().client();
        List<Entry> entries = version.variants() == null ? null : version.variants().get(variant);
        List<String> llRanges = new ArrayList<>();
        List<String> gameRanges = new ArrayList<>();
        if (entries != null) {
            for (Entry e : entries) {
                if (e == null || !"client".equals(e.side())) continue;
                for (Map.Entry<String, String> dep : e.deps().entrySet()) {
                    String nk = SourceChecks.expandShort(SourceChecks.trim(dep.getKey()));
                    String rng = SourceChecks.trim(dep.getValue());
                    if (nk.isEmpty() || rng.isEmpty() || nk.startsWith("@")) continue;
                    if (CatalogOps.isLeviLamina(nk)) {
                        if (!llRanges.contains(rng)) llRanges.add(rng);
                    } else if (SourceChecks.isClientGameDependency(nk)) {
                        if (!gameRanges.contains(rng)) gameRanges.add(rng);
                    }
                }
            }
        }
        if (catalogGames != null) {
            if (!inGameReleaseList(catalogGames, game)) return false;
        } else if (!gameRanges.isEmpty()) {
            boolean matched = false;
            for (String r : gameRanges) {
                if (Versions.gameSatisfies(game, r)) {
                    matched = true;
                    break;
                }
            }
            if (!matched) return false;
        }
        if (!llRanges.isEmpty()) {
            if (loaders == null || loaders.isEmpty()) return false;
            List<String> vs = loaders.versions(game.build());
            if (vs.isEmpty()) vs = loaders.versions(game.release());
            return compatibleWithAny(llRanges, vs);
        }
        return true;
    }

    public static InstallPlan decide(PlanInput input) {
        if (input == null) throw new NullPointerException("input");
        List<VariantVersion> files = new ArrayList<>();
        if (input.variant() != null) {
            files.addAll(input.variant().versions());
            files.sort((a, b) -> -Versions.compare(a.version(), b.version()));
        }
        GameVersion game = input.game();
        LoaderList loaders = input.loaders();
        boolean hasDb = loaders != null && !loaders.isEmpty();
        InstallState loader = input.loader() == null ? new InstallState(false, false, null, null) : input.loader();
        InstallState pkg = input.pkg() == null ? new InstallState(false, false, null, null) : input.pkg();
        String installedLoader = loader.installed() ? SourceChecks.trim(loader.version()) : "";

        VariantVersion file = null;
        String want = SourceChecks.trim(input.version());
        if (!want.isEmpty()) {
            String w = VersionsInternal.normalizeSemverInput(want);
            for (VariantVersion f : files) {
                if (VersionsInternal.normalizeSemverInput(f.version()).equalsIgnoreCase(w)) {
                    file = f;
                    break;
                }
            }
            if (file == null) {
                return new InstallPlan(want, false, Collections.<String>emptyList(), null, false,
                        "install", ErrorCodes.ERR_PKG_VERSION_NOT_FOUND);
            }
        } else {
            for (boolean fitInstalled : new boolean[]{true, false}) {
                for (boolean stableOnly : new boolean[]{true, false}) {
                    for (VariantVersion f : files) {
                        if (stableOnly && f.prerelease()) continue;
                        if (!variantSupportsGame(f, game, loaders)) continue;
                        if (fitInstalled && !variantFitsInstalledLoader(f, installedLoader)) continue;
                        file = f;
                        break;
                    }
                    if (file != null) break;
                }
                if (file != null) break;
            }
            if (file == null && !files.isEmpty()) file = files.get(0);
            if (file == null) {
                return new InstallPlan(null, false, Collections.<String>emptyList(), null, false,
                        "install", ErrorCodes.ERR_PKG_VERSION_NOT_FOUND);
            }
        }

        boolean requiresLoader = !file.loaderRanges().isEmpty();
        boolean requiresGame = file.games() != null || !file.gameRanges().isEmpty();
        boolean gameCompatible = variantSupportsGame(file, game, loaders);
        boolean llInstalled = loader.installed();
        boolean loaderCompatible = llInstalled && !installedLoader.isEmpty()
                && compatibleWithRanges(installedLoader, file.loaderRanges());
        boolean checkFailed = requiresLoader && !llInstalled && !SourceChecks.trim(loader.error()).isEmpty();
        boolean needsLoader = requiresLoader && !checkFailed && !loaderCompatible;
        boolean replacesLoader = needsLoader && llInstalled;

        List<String> loaderChoices = new ArrayList<>();
        if (requiresLoader && game != null && hasDb) {
            List<String> forGame = loaderVersionsForGame(loaders, game);
            for (String v : forGame) {
                if (compatibleWithRanges(v, file.loaderRanges())) loaderChoices.add(v);
            }
            loaderChoices.sort((a, b) -> -Versions.compare(a, b));
        }

        String chosenLoader = null;
        boolean loaderDowngrade = false;
        if (needsLoader) {
            String wantLoader = SourceChecks.trim(input.loaderVersion());
            if (!wantLoader.isEmpty()) {
                for (String v : loaderChoices) {
                    if (VersionsInternal.normalizeSemverInput(v).equalsIgnoreCase(
                            VersionsInternal.normalizeSemverInput(wantLoader))) {
                        chosenLoader = v;
                    }
                }
            } else {
                for (String v : loaderChoices) {
                    if (Versions.isStable(v)) {
                        chosenLoader = v;
                        break;
                    }
                }
                if (chosenLoader == null && !loaderChoices.isEmpty()) {
                    chosenLoader = loaderChoices.get(0);
                }
            }
            loaderDowngrade = replacesLoader && !installedLoader.isEmpty() && chosenLoader != null
                    && comparePlanVersions(chosenLoader, installedLoader) < 0;
        }

        String installedVer = SourceChecks.trim(pkg.version());
        String action;
        if (!pkg.installed()) {
            action = "install";
        } else if (installedVer.isEmpty()) {
            action = "reinstall";
        } else {
            int d = comparePlanVersions(file.version(), installedVer);
            if (d > 0) action = "upgrade";
            else if (d < 0) action = "downgrade";
            else if (!pkg.explicit()) action = "mark";
            else action = "reinstall";
        }

        String blocker = null;
        if (requiresLoader && !hasDb) {
            blocker = ErrorCodes.ERR_FETCH_LL_DB;
        } else if ((requiresLoader || requiresGame) && !gameCompatible) {
            blocker = ErrorCodes.ERR_PKG_GAME_VERSION_UNSUPPORTED;
        } else if (checkFailed) {
            blocker = ErrorCodes.ERR_PKG_QUERY_FAILED;
        } else if (needsLoader && loaderChoices.isEmpty()) {
            blocker = ErrorCodes.ERR_LL_NO_COMPATIBLE_VERSION;
        } else if (needsLoader && chosenLoader == null) {
            blocker = ErrorCodes.ERR_LL_VERSION_UNSUPPORTED;
        }

        return new InstallPlan(file.version(), needsLoader, loaderChoices, chosenLoader, loaderDowngrade, action, blocker);
    }

    public static SetupTarget setupTarget(List<String> loaderRanges, List<String> gameRanges,
            LoaderList loaders, List<GameVersion> games) {
        boolean byLoader = loaderRanges != null && !loaderRanges.isEmpty();
        boolean byGame = gameRanges != null && !gameRanges.isEmpty();
        if (games == null || games.isEmpty() || (!byLoader && !byGame)) return null;

        if (!byLoader) {
            GameVersion best = null;
            for (GameVersion g : games) {
                if (g == null || g.preview()) continue;
                if (!satisfiesAllGameRanges(g, gameRanges)) continue;
                if (best == null || compareGameNewestFirst(g, best) < 0) best = g;
            }
            return best == null ? null : new SetupTarget(best, null);
        }

        if (loaders == null || loaders.isEmpty()) return null;
        List<String> matchingLoaderGames = new ArrayList<>();
        for (String lg : loaders.games()) {
            GameVersion parsed = Versions.parseGame(lg);
            if (parsed == null) continue;
            if (!byGame || satisfiesAllGameRanges(parsed, gameRanges)) {
                matchingLoaderGames.add(lg);
            }
        }
        Set<String> seenLoaders = new LinkedHashSet<>();
        for (String lg : matchingLoaderGames) {
            for (String v : loaders.versions(lg)) {
                if (compatibleWithRanges(v, loaderRanges)) seenLoaders.add(v);
            }
        }
        List<String> sortedLoaders = new ArrayList<>(seenLoaders);
        sortedLoaders.sort((a, b) -> {
            boolean sa = Versions.isStable(a), sb = Versions.isStable(b);
            if (sa != sb) return sa ? -1 : 1;
            return -Versions.compare(a, b);
        });
        for (String ll : sortedLoaders) {
            for (String lg : matchingLoaderGames) {
                if (!loaders.versions(lg).contains(ll)) continue;
                GameVersion release = findMatchingRelease(lg, games);
                if (release != null) return new SetupTarget(release, ll);
            }
        }
        return null;
    }

    // ---- Internal helpers ----

    static int compareVariantNames(String a, String b) {
        int d = variantRank(a) - variantRank(b);
        return d != 0 ? d : a.compareTo(b);
    }

    private static int variantRank(String k) {
        return "client".equals(k) ? 0 : k.isEmpty() ? 1 : 2;
    }

    static boolean selectsClientPlatform(String entryPlatform, String rid) {
        return entryPlatform != null && !entryPlatform.isEmpty()
                && rid != null && !rid.isEmpty()
                && SourceChecks.asciiEqualsIgnoreCase(entryPlatform, rid);
    }

    private static boolean inGameReleaseList(List<String> games, GameVersion game) {
        if (games == null || game == null || game.release() == null) return false;
        return games.contains(game.release());
    }

    private static boolean rangeContainsOrInvalid(String range, String installed) {
        if (installed == null) return false;
        SemVerCore.Range r = SemVerCore.Range.parse(range == null ? "" : range);
        SemVerCore v = SemVerCore.parse(VersionsInternal.normalizeSemverInput(installed));
        return r == null || v == null || r.matches(v);
    }

    private static boolean gameRangeContainsOrInvalid(String range, GameVersion game) {
        if (game == null) return false;
        SemVerCore.Range r = SemVerCore.Range.parse(range == null ? "" : range);
        if (r == null) return true;
        return Versions.gameSatisfies(game, range);
    }

    private static boolean satisfiesAllGameRanges(GameVersion game, List<String> ranges) {
        if (ranges == null) return true;
        for (String r : ranges) {
            if (!Versions.gameSatisfies(game, r)) return false;
        }
        return true;
    }

    private static GameVersion findMatchingRelease(String loaderGame, List<GameVersion> games) {
        for (GameVersion g : games) {
            if (g == null || g.preview()) continue;
            if (Versions.gamesEqual(g.build(), loaderGame) || Versions.gamesEqual(g.release(), loaderGame)) {
                return g;
            }
        }
        return null;
    }

    private static int compareGameNewestFirst(GameVersion a, GameVersion b) {
        int c = VersionsInternal.compareVersions(b.build(), a.build());
        return c != 0 ? c : b.build().compareTo(a.build());
    }

    static boolean compatibleWithRanges(String version, List<String> ranges) {
        if (ranges == null) return false;
        SemVerCore v = SemVerCore.parse(VersionsInternal.normalizeSemverInput(version));
        if (v == null) return false;
        for (String r : ranges) {
            SemVerCore.Range range = SemVerCore.Range.parse(SourceChecks.trim(r));
            if (range != null && range.matches(v)) return true;
        }
        return false;
    }

    static boolean compatibleWithAny(List<String> ranges, List<String> versions) {
        if (versions == null) return false;
        for (String v : versions) if (compatibleWithRanges(v, ranges)) return true;
        return false;
    }

    private static List<String> loaderVersionsForGame(LoaderList loaders, GameVersion game) {
        if (loaders == null || game == null) return Collections.emptyList();
        List<String> vs = loaders.versions(game.build());
        if (!vs.isEmpty()) return vs;
        return loaders.versions(game.release());
    }

    private static boolean variantSupportsGame(VariantVersion f, GameVersion game, LoaderList loaders) {
        boolean namesGame = f.games() != null || !f.gameRanges().isEmpty();
        if (namesGame) {
            if (game == null) return false;
            if (f.games() != null) {
                if (!inGameReleaseList(f.games(), game)) return false;
            } else {
                boolean matched = false;
                for (String r : f.gameRanges()) {
                    if (Versions.gameSatisfies(game, r)) {
                        matched = true;
                        break;
                    }
                }
                if (!matched) return false;
            }
        }
        if (f.loaderRanges().isEmpty()) return true;
        if (loaders == null || loaders.isEmpty() || game == null) return false;
        return compatibleWithAny(f.loaderRanges(), loaderVersionsForGame(loaders, game));
    }

    private static boolean variantFitsInstalledLoader(VariantVersion f, String installedLoader) {
        if (f.loaderRanges().isEmpty() || installedLoader.isEmpty()) return true;
        return compatibleWithRanges(installedLoader, f.loaderRanges());
    }

    private static int comparePlanVersions(String a, String b) {
        SemVerCore av = SemVerCore.parse(VersionsInternal.normalizeSemverInput(a));
        SemVerCore bv = SemVerCore.parse(VersionsInternal.normalizeSemverInput(b));
        return av != null && bv != null ? Integer.signum(av.compareTo(bv))
                : VersionsInternal.compareVersions(a, b);
    }

    static String normalizeTag(String tag) {
        String lower = SourceChecks.key(tag);
        return lower.startsWith("category:") ? lower.substring("category:".length()) : lower;
    }

    static boolean hiddenTag(String normalized) {
        return normalized.isEmpty() || HIDDEN_TAGS.contains(normalized)
                || normalized.startsWith("platform:") || normalized.startsWith("type:");
    }

    static String tagKey(String tag) {
        String n = normalizeTag(tag);
        if (hiddenTag(n)) return null;
        FeaturedTag f = FEATURED_BY_TAG.get(n);
        return f != null ? f.id() : n;
    }

    static List<String> tagKeys(List<String> tags) {
        Set<String> out = new LinkedHashSet<>();
        for (String t : tags) {
            String k = tagKey(t);
            if (k != null) out.add(k);
        }
        return new ArrayList<>(out);
    }

    static List<String> visibleTags(List<String> tags) {
        Set<String> out = new LinkedHashSet<>();
        for (String t : tags) {
            String n = normalizeTag(t);
            if (!hiddenTag(n)) out.add(n);
        }
        return new ArrayList<>(out);
    }

    private static boolean hiddenPackage(Package p) {
        String name = SourceChecks.key(p.name());
        String id = SourceChecks.key(p.identifier());
        String last = id.substring(id.lastIndexOf('/') + 1);
        return HIDDEN_PACKAGES.contains(name) || HIDDEN_PACKAGES.contains(id) || HIDDEN_PACKAGES.contains(last);
    }

    private static boolean wordChar(char c) {
        return Character.isLetterOrDigit(c);
    }

    private static int matchQuality(String text, String token) {
        int best = 0;
        for (int at = text.indexOf(token); at >= 0 && best < 3; at = text.indexOf(token, at + 1)) {
            boolean start = at == 0 || !wordChar(text.charAt(at - 1));
            int end = at + token.length();
            boolean last = end >= text.length() || !wordChar(text.charAt(end));
            best = Math.max(best, start ? (last ? 3 : 2) : 1);
        }
        return best;
    }

    private static String[] searchFields(Package p) {
        Set<String> words = new LinkedHashSet<>();
        for (String t : visibleTags(p.tags())) {
            FeaturedTag f = FEATURED_BY_TAG.get(t);
            if (f != null) words.addAll(f.labels().values());
        }
        words.addAll(visibleTags(p.tags()));
        String id = p.identifier();
        String repo = id.contains("/") ? id.substring(id.indexOf('/') + 1).replace('/', ' ') : "";
        return new String[]{
                SourceChecks.key(p.name()),
                SourceChecks.key(repo + " " + p.owner()),
                SourceChecks.key(String.join(" ", words)),
                SourceChecks.key(p.description())
        };
    }

    private static final int[] WEIGHTS = {3, 2, 2, 1};

    private static Map<String, Integer> textScores(List<Package> pkgs, String text) {
        String q = SourceChecks.key(text);
        if (q.isEmpty()) return null;
        Set<String> tokens = new LinkedHashSet<>(Arrays.asList(q.split("[\\p{IsWhite_Space},，、]+")));
        tokens.remove("");
        if (tokens.isEmpty()) return null;
        Map<String, Integer> out = new HashMap<>();
        for (Package p : pkgs) {
            String[] f = searchFields(p);
            int total = 0;
            boolean all = true;
            for (String token : tokens) {
                int score = 0;
                for (int i = 0; i < f.length; i++) score += WEIGHTS[i] * matchQuality(f[i], token);
                if (score == 0) {
                    all = false;
                    break;
                }
                total += score;
            }
            if (all) out.put(p.identifier(), total + (f[0].equals(q) ? 100 : 0));
        }
        return out;
    }

    private static boolean anyEqualIgnoreCase(Collection<String> values, String v) {
        if (v == null) return false;
        for (String x : values) if (x != null && x.equalsIgnoreCase(v)) return true;
        return false;
    }

    private static String normalizeLoaderFilter(String v) {
        String n = VersionsInternal.normalizeSemverInput(v);
        Matcher m = LL_FILTER.matcher(n);
        return m.find() ? m.group(1) : n;
    }

    private static boolean matchesFilters(Package p, Query q) {
        if (!q.category().isEmpty() && Collections.disjoint(q.category(), categories(p))) {
            return false;
        }
        if (!q.gameVersions().isEmpty()) {
            List<String> gvs = new ArrayList<>();
            if (p.games() != null) {
                if (p.games().client() != null) gvs.addAll(p.games().client());
                if (p.games().server() != null) gvs.addAll(p.games().server());
            }
            if (!gvs.isEmpty() && Collections.disjoint(q.gameVersions(), gvs)) {
                return false;
            }
        }
        List<String> keys = tagKeys(p.tags());
        if (!keys.containsAll(q.tags().include()) || !Collections.disjoint(keys, q.tags().exclude())) {
            return false;
        }
        if (!q.license().isEmpty()
                && !q.license().contains(p.licenseFamily())
                && !anyEqualIgnoreCase(q.license(), p.license())) {
            return false;
        }
        for (String d : q.deps()) {
            if (!anyEqualIgnoreCase(p.deps().keySet(), d)) return false;
        }
        if (!q.authors().isEmpty() && !anyEqualIgnoreCase(q.authors(), p.owner())) {
            return false;
        }
        if (q.loaders() != null && !q.loaders().isEmpty() && !SourceChecks.trim(q.loaderVersion()).isEmpty()) {
            String normalized = normalizeLoaderFilter(q.loaderVersion());
            List<String> llRanges = new ArrayList<>();
            for (Variant v : p.variants()) {
                for (VariantVersion vv : v.versions()) llRanges.addAll(vv.loaderRanges());
            }
            return !llRanges.isEmpty() && compatibleWithRanges(normalized, llRanges);
        }
        return true;
    }

    private static void sortPackages(List<Package> list, String key, Map<String, Integer> scores) {
        Comparator<Package> popular = Comparator.comparingDouble(Package::percentile);
        Comparator<Package> updated = (a, b) -> Long.compare(CatalogOps.parseTimestamp(b.updated()), CatalogOps.parseTimestamp(a.updated()));
        Comparator<Package> c;
        if ("popularity".equals(key)) {
            c = popular.thenComparing(updated);
        } else if ("updated".equals(key)) {
            c = updated.thenComparing(popular);
        } else if ("newest".equals(key)) {
            c = Comparator.<Package>comparingLong(p -> -CatalogOps.parseTimestamp(p.created())).thenComparing(popular);
        } else {
            list.sort(Comparator.comparingInt(p -> scores == null ? 0 : -scores.getOrDefault(p.identifier(), 0)));
            return;
        }
        list.sort(c.thenComparing(p -> SourceChecks.key(p.identifier())));
    }

    private static List<String> byFrequency(List<String> values) {
        Map<String, Integer> n = new LinkedHashMap<>();
        for (String v : values) n.merge(v, 1, Integer::sum);
        List<String> keys = new ArrayList<>(n.keySet());
        keys.sort(Comparator.<String>comparingInt(k -> -n.get(k)).thenComparing(TEXT_ORDER));
        return keys;
    }
}

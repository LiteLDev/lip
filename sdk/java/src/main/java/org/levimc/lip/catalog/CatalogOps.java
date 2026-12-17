package org.levimc.lip.catalog;

import com.google.gson.JsonElement;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.time.OffsetDateTime;
import java.time.ZoneOffset;
import java.time.format.DateTimeParseException;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.TreeMap;

import okhttp3.HttpUrl;

import org.levimc.lip.internal.SourceChecks;
import org.levimc.lip.internal.VersionsInternal;
import org.levimc.lip.internal.catalog.CatalogWire;
import org.levimc.lip.versions.Versions;

/** Package-private helpers converting wire JSON DTOs into public catalog models and computing popularity/inheritance. */
final class CatalogOps {
    private static final int MAX_INHERIT_DEPTH = 8;
    private static final Map<String, String> LICENSE_OVERRIDES = new HashMap<>();

    static {
        LICENSE_OVERRIDES.put("copper-lamp/bschat", "AGPL-3.0");
        LICENSE_OVERRIDES.put("ieckseyr/hologramlib", "MIT");
    }

    private CatalogOps() {
    }

    static Detail parseDetailJson(String json) {
        CatalogWire.DetailDoc doc = CatalogWire.GSON.fromJson(json, CatalogWire.DetailDoc.class);
        if (doc == null) doc = new CatalogWire.DetailDoc();
        return toDetail(doc);
    }

    static Detail toDetail(CatalogWire.DetailDoc d) {
        String id = SourceChecks.trim(d.id);
        Games games = toGames(d.games);
        DetailLatest latest = d.latest == null ? null : new DetailLatest(d.latest.version, d.latest.variant);
        Map<String, DetailDependency> dependencies = new LinkedHashMap<>();
        if (d.dependencies != null) {
            for (Map.Entry<String, CatalogWire.RefDoc> e : d.dependencies.entrySet()) {
                CatalogWire.RefDoc r = e.getValue();
                if (r == null) continue;
                dependencies.put(e.getKey(), new DetailDependency(r.id, r.name, r.owner, r.url));
            }
        }
        List<DetailVersion> versions = new ArrayList<>();
        for (CatalogWire.VersionDoc v : CatalogWire.list(d.versions)) {
            if (v == null) continue;
            Map<String, List<Entry>> vars = null;
            if (v.variants != null) {
                vars = new LinkedHashMap<>();
                for (Map.Entry<String, List<CatalogWire.EntryDoc>> ve : v.variants.entrySet()) {
                    List<Entry> es = new ArrayList<>();
                    for (CatalogWire.EntryDoc ed : CatalogWire.list(ve.getValue())) {
                        if (ed == null) continue;
                        es.add(new Entry(ed.side, ed.platform, ed.deps));
                    }
                    vars.put(ve.getKey(), es);
                }
            }
            List<String> builds = v.builds == null ? Collections.<String>emptyList() : CatalogWire.list(v.builds.client);
            versions.add(new DetailVersion(v.version, v.format, v.released, vars, toGames(v.games), builds));
        }
        List<Readme> readmes = new ArrayList<>();
        for (CatalogWire.ReadmeDoc r : CatalogWire.list(d.readmes)) {
            if (r != null && !SourceChecks.trim(r.text).isEmpty()) {
                readmes.add(new Readme(r.lang, r.text));
            }
        }
        long stars = (long) count(d.stars);
        Long downloads = toDownloadsLong(d.downloads);
        String url = SourceChecks.trim(d.url);
        String repo = SourceChecks.trim(d.repository);
        if (url.isEmpty()) url = normalizeHttpUrl(repo);
        if (url.isEmpty()) url = inferProjectUrl(id);
        return new Detail(
                id,
                SourceChecks.trim(d.name),
                SourceChecks.trim(d.description),
                SourceChecks.trim(d.owner),
                url,
                repo,
                d.license == null || d.license.trim().isEmpty() ? null : d.license.trim(),
                CatalogWire.list(d.tags),
                CatalogWire.list(d.side),
                CatalogWire.list(d.platform),
                latestDeps(d),
                stars,
                downloads,
                SourceChecks.trim(d.updated),
                SourceChecks.trim(d.created),
                toRequiredByLong(d.requiredBy),
                CatalogWire.list(d.kinds),
                games,
                latest,
                dependencies,
                versions,
                readmes);
    }

    private static Games toGames(CatalogWire.GamesDoc g) {
        if (g == null) return null;
        return new Games(cleanStrings(g.server), cleanStrings(g.client));
    }

    private static List<String> cleanStrings(List<String> in) {
        if (in == null) return null;
        List<String> out = new ArrayList<>();
        for (String s : in) {
            String t = SourceChecks.trim(s);
            if (!t.isEmpty() && !out.contains(t)) out.add(t);
        }
        return out.isEmpty() ? null : out;
    }

    static double count(double v) {
        return Double.isNaN(v) || v <= 0 || v != Math.floor(v) ? 0 : v;
    }

    static double count(JsonElement v) {
        if (v == null || !v.isJsonPrimitive() || !v.getAsJsonPrimitive().isNumber()) return 0;
        BigDecimal d;
        try {
            d = v.getAsJsonPrimitive().getAsBigDecimal();
        } catch (NumberFormatException e) {
            return 0;
        }
        if (d.signum() <= 0 || d.stripTrailingZeros().scale() > 0) return 0;
        return d.doubleValue();
    }

    private static Long toDownloadsLong(JsonElement v) {
        if (v == null || v.isJsonNull()) return null;
        return (long) count(v);
    }

    private static long toRequiredByLong(JsonElement v) {
        if (v == null || v.isJsonNull()) return 0L;
        if (v.isJsonArray()) return v.getAsJsonArray().size();
        return (long) count(v);
    }

    private static String str(JsonElement v) {
        return v != null && v.isJsonPrimitive() && v.getAsJsonPrimitive().isString() ? v.getAsString() : null;
    }

    static Map<String, Stats> computeStats(CatalogWire.IndexDoc doc) {
        List<String> ids = new ArrayList<>();
        List<Double> starsList = new ArrayList<>();
        List<Double> dlList = new ArrayList<>();
        List<Long> dlRaw = new ArrayList<>();
        Set<String> seen = new HashSet<>();
        for (CatalogWire.ModDoc m : CatalogWire.list(doc == null ? null : doc.mods)) {
            if (m == null) continue;
            String id = str(m.id);
            if (id == null || id.isEmpty() || !seen.add(SourceChecks.asciiLower(id))) continue;
            ids.add(id);
            starsList.add(count(m.stars));
            dlList.add(count(m.downloads));
            dlRaw.add(toDownloadsLong(m.downloads));
        }
        return computeStatsFromLists(ids, starsList, dlList, dlRaw);
    }

    static Map<String, Stats> computeStatsFromLists(List<String> ids, List<Double> starsList,
            List<Double> dlList, List<Long> dlRaw) {
        int n = ids.size();
        double[] s = new double[n];
        double[] d = new double[n];
        for (int i = 0; i < n; i++) {
            s[i] = starsList.get(i);
            d[i] = dlList.get(i);
        }
        Arrays.sort(s);
        Arrays.sort(d);
        Map<String, Stats> out = new LinkedHashMap<>();
        for (int i = 0; i < n; i++) {
            int k = Math.max(above(s, starsList.get(i)), above(d, dlList.get(i)));
            double sk = s[n - 1 - k], dk = d[n - 1 - k];
            long heat = Math.round(Math.sqrt((sk + 1.0) * (dk + 1.0))) - 1;
            double percentile = (double) k / n;
            out.put(ids.get(i), new Stats((long) starsList.get(i).doubleValue(),
                    dlRaw == null ? Long.valueOf((long) dlList.get(i).doubleValue()) : dlRaw.get(i),
                    percentile, heat));
        }
        return out;
    }

    private static int above(double[] ascending, double v) {
        int lo = 0, hi = ascending.length;
        while (lo < hi) {
            int mid = (lo + hi) >>> 1;
            if (ascending[mid] <= v) lo = mid + 1;
            else hi = mid;
        }
        return ascending.length - lo;
    }

    private static boolean containsIgnoreCase(JsonElement values, String want) {
        if (values == null || !values.isJsonArray()) return false;
        for (JsonElement v : values.getAsJsonArray()) {
            if (SourceChecks.trim(str(v)).equalsIgnoreCase(want)) return true;
        }
        return false;
    }

    static Map<String, String> matchingMods(CatalogWire.IndexDoc doc, String side, String platform) {
        Map<String, String> out = new LinkedHashMap<>();
        Set<String> seen = new HashSet<>();
        for (CatalogWire.ModDoc m : CatalogWire.list(doc == null ? null : doc.mods)) {
            if (m == null) continue;
            String id = str(m.id);
            if (id == null || id.isEmpty() || !seen.add(SourceChecks.asciiLower(id))) continue;
            boolean sideOk = side == null || side.isEmpty() || containsIgnoreCase(m.side, side);
            boolean platOk = platform == null || platform.isEmpty() || containsIgnoreCase(m.platform, platform);
            if (sideOk && platOk) out.put(id, str(m.description));
        }
        return out;
    }

    static Set<String> modpacks(CatalogWire.IndexDoc doc) {
        Set<String> out = new HashSet<>();
        for (CatalogWire.ModDoc m : CatalogWire.list(doc == null ? null : doc.mods)) {
            if (m == null || m.kinds == null || !m.kinds.isJsonArray()) continue;
            boolean modpack = false;
            for (JsonElement k : m.kinds.getAsJsonArray()) modpack |= "modpack".equals(str(k));
            String id = str(m.id);
            if (id != null && !id.isEmpty() && modpack) out.add(id);
        }
        return out;
    }

    static List<Package> buildPackages(List<CatalogWire.DetailDoc> details, String side, String platform) {
        fillMissingPopularity(details);
        List<Package> out = new ArrayList<>();
        Set<String> seen = new HashSet<>();
        for (CatalogWire.DetailDoc d : CatalogWire.list(details)) {
            Package p = parsePackage(d, side, platform);
            if (p != null && seen.add(p.identifier())) out.add(p);
        }
        return inheritRanges(out);
    }

    private static void fillMissingPopularity(List<CatalogWire.DetailDoc> details) {
        boolean missing = false;
        for (CatalogWire.DetailDoc x : CatalogWire.list(details)) {
            if (x != null && (x.catalogPercentile == null || x.catalogHeat == null)) {
                missing = true;
                break;
            }
        }
        if (!missing) return;
        List<String> ids = new ArrayList<>();
        List<Double> stars = new ArrayList<>();
        List<Double> dls = new ArrayList<>();
        Set<String> seen = new HashSet<>();
        for (CatalogWire.DetailDoc x : CatalogWire.list(details)) {
            if (x == null) continue;
            String id = SourceChecks.trim(x.id);
            if (id.isEmpty() || !seen.add(SourceChecks.asciiLower(id))) continue;
            ids.add(id);
            stars.add(count(x.stars));
            dls.add(count(x.downloads));
        }
        Map<String, Stats> stats = computeStatsFromLists(ids, stars, dls, null);
        for (CatalogWire.DetailDoc x : CatalogWire.list(details)) {
            if (x == null || x.catalogPercentile != null && x.catalogHeat != null) continue;
            Stats st = stats.get(SourceChecks.trim(x.id));
            if (st != null) {
                x.catalogPercentile = st.percentile();
                x.catalogHeat = st.heat();
            }
        }
    }

    static Package parsePackage(CatalogWire.DetailDoc d, String side, String platform) {
        String id = d == null ? "" : SourceChecks.trim(d.id);
        if (id.isEmpty()) return null;
        List<Variant> variants = buildVariants(d, id, side, SourceChecks.trim(platform));
        if (variants.isEmpty()) return null;
        String name = SourceChecks.trim(d.name);
        if (name.isEmpty()) name = id.substring(id.lastIndexOf('/') + 1);
        String owner = SourceChecks.trim(d.owner);
        if (owner.isEmpty()) owner = inferAuthor(id);
        String description = SourceChecks.trim(d.catalogDescription != null ? d.catalogDescription : d.description);
        String url = normalizeHttpUrl(d.url);
        if (url.isEmpty()) url = normalizeHttpUrl(d.repository);
        if (url.isEmpty()) url = inferProjectUrl(id);
        String lic = licenseOf(id, d.license);
        String licFamily = Catalog.licenseFamily(lic);
        boolean modpack = d.catalogModpack != null ? d.catalogModpack : isModpack(d.kinds);
        List<String> kinds = computeKinds(d, id, modpack);
        List<String> versions = new ArrayList<>();
        Variant preferred = variants.get(0);
        for (VariantVersion vv : preferred.versions()) versions.add(vv.version());
        List<Readme> readmes = new ArrayList<>();
        for (CatalogWire.ReadmeDoc r : CatalogWire.list(d.readmes)) {
            if (r != null && !SourceChecks.trim(r.text).isEmpty()) readmes.add(new Readme(r.lang, r.text));
        }
        return new Package(
                id, name, description, owner, url,
                lic.isEmpty() ? null : lic, licFamily,
                CatalogWire.list(d.tags),
                distinctTrimmed(d.side),
                distinctTrimmed(d.platform),
                latestDeps(d),
                (long) count(d.stars),
                toDownloadsLong(d.downloads),
                d.catalogPercentile != null ? d.catalogPercentile : 1.0,
                d.catalogHeat != null ? d.catalogHeat : -1L,
                SourceChecks.trim(d.updated),
                SourceChecks.trim(d.created),
                toRequiredByLong(d.requiredBy),
                kinds,
                modpack,
                toGames(d.games),
                versions,
                variants,
                preferred.key(),
                readmes);
    }

    private static List<Variant> buildVariants(CatalogWire.DetailDoc d, String id, String side, String platform) {
        Map<String, Map<String, List<CatalogWire.EntryDoc>>> byName = new LinkedHashMap<>();
        Set<String> qualifying = new HashSet<>();
        Map<String, List<String>> gamesOf = new HashMap<>();
        for (CatalogWire.VersionDoc ver : CatalogWire.list(d.versions)) {
            String version = ver == null ? "" : SourceChecks.trim(ver.version);
            if (version.isEmpty() || ver.variants == null) continue;
            List<String> games = ver.games == null ? null
                    : "server".equals(side) ? cleanStrings(ver.games.server) : cleanStrings(ver.games.client);
            if (games != null) gamesOf.putIfAbsent(version, games);
            for (Map.Entry<String, List<CatalogWire.EntryDoc>> va : ver.variants.entrySet()) {
                for (CatalogWire.EntryDoc e : CatalogWire.list(va.getValue())) {
                    if (e == null || !side.equals(e.side)) continue;
                    byName.computeIfAbsent(va.getKey(), k -> new LinkedHashMap<>())
                            .computeIfAbsent(version, k -> new ArrayList<>()).add(e);
                    if (platform.isEmpty() || SourceChecks.asciiEqualsIgnoreCase(e.platform, platform)) {
                        qualifying.add(va.getKey());
                    }
                }
            }
        }
        String preferred = preferredVariant(d, side, platform);
        List<Variant> out = new ArrayList<>();
        for (Map.Entry<String, Map<String, List<CatalogWire.EntryDoc>>> v : byName.entrySet()) {
            if (!qualifying.contains(v.getKey())) continue;
            List<VariantVersion> vvs = new ArrayList<>();
            for (Map.Entry<String, List<CatalogWire.EntryDoc>> f : v.getValue().entrySet()) {
                List<CatalogWire.EntryDoc> mine = new ArrayList<>();
                for (CatalogWire.EntryDoc e : f.getValue()) {
                    if (platform.isEmpty() || SourceChecks.asciiEqualsIgnoreCase(e.platform, platform)) mine.add(e);
                }
                Map<String, String> merged = mergedDeps(mine);
                Map<String, String> allDeps = new LinkedHashMap<>();
                List<String> ll = new ArrayList<>();
                List<String> game = new ArrayList<>();
                boolean modpack = false;
                for (Map.Entry<String, String> dep : merged.entrySet()) {
                    String nk = SourceChecks.expandShort(SourceChecks.trim(dep.getKey()));
                    String rng = SourceChecks.trim(dep.getValue());
                    if (nk.isEmpty() || rng.isEmpty()) continue;
                    if (nk.startsWith("@")) {
                        modpack |= SourceChecks.MODPACK_KEY.equals(nk) && SourceChecks.MODPACK_VALUE.equals(rng);
                        continue;
                    }
                    allDeps.put(nk, rng);
                    if (isLeviLamina(nk)) {
                        if (!ll.contains(rng)) ll.add(rng);
                    } else if (SourceChecks.isClientGameDependency(nk)
                            || ("server".equals(side) && SourceChecks.isGameDependencyKey(nk))) {
                        if (!game.contains(rng)) game.add(rng);
                    }
                }
                vvs.add(new VariantVersion(f.getKey(), Versions.isPrerelease(f.getKey()),
                        allDeps, ll, game, gamesOf.get(f.getKey()), modpack));
            }
            vvs.sort((a, b) -> -Versions.compare(a.version(), b.version()));
            String arg = v.getKey().isEmpty() ? id : id + "#" + v.getKey();
            out.add(new Variant(v.getKey(), arg, vvs));
        }
        out.sort((x, y) -> x.key().equals(preferred) != y.key().equals(preferred)
                ? (x.key().equals(preferred) ? -1 : 1)
                : Catalog.compareVariantNames(x.key(), y.key()));
        return out;
    }

    private static String preferredVariant(CatalogWire.DetailDoc d, String side, String platform) {
        List<CatalogWire.VersionDoc> versions = new ArrayList<>();
        for (CatalogWire.VersionDoc v : CatalogWire.list(d.versions)) {
            if (v != null && !SourceChecks.trim(v.version).isEmpty() && v.variants != null) versions.add(v);
        }
        versions.sort((x, y) -> -Versions.compare(SourceChecks.trim(x.version), SourceChecks.trim(y.version)));
        for (CatalogWire.VersionDoc v : versions) {
            String best = null;
            for (Map.Entry<String, List<CatalogWire.EntryDoc>> e : v.variants.entrySet()) {
                for (CatalogWire.EntryDoc x : CatalogWire.list(e.getValue())) {
                    if (x != null && side.equals(x.side)
                            && (platform.isEmpty() || SourceChecks.asciiEqualsIgnoreCase(x.platform, platform))) {
                        if (best == null || Catalog.compareVariantNames(e.getKey(), best) < 0) best = e.getKey();
                        break;
                    }
                }
            }
            if (best != null) return best;
        }
        return null;
    }

    private static Map<String, String> mergedDeps(List<CatalogWire.EntryDoc> entries) {
        Map<String, String> out = new LinkedHashMap<>();
        for (CatalogWire.EntryDoc e : entries) {
            if (e.deps == null) continue;
            for (Map.Entry<String, String> x : new TreeMap<>(e.deps).entrySet()) {
                String nk = SourceChecks.trim(x.getKey()), rng = SourceChecks.trim(x.getValue());
                if (!nk.isEmpty() && !rng.isEmpty()) out.putIfAbsent(nk, rng);
            }
        }
        return out;
    }

    private static List<Package> inheritRanges(List<Package> packages) {
        Map<String, Package> byKey = new HashMap<>();
        for (Package p : packages) byKey.put(lookupKey(p.identifier()), p);
        List<Package> out = new ArrayList<>(packages.size());
        for (Package p : packages) {
            boolean changed = false;
            List<Variant> variants = new ArrayList<>();
            for (Variant v : p.variants()) {
                boolean vChanged = false;
                List<VariantVersion> vvs = new ArrayList<>();
                for (VariantVersion vv : v.versions()) {
                    if ((vv.games() == null || vv.games().isEmpty())
                            && vv.loaderRanges().isEmpty() && vv.gameRanges().isEmpty()
                            && !otherDeps(vv.deps()).isEmpty()) {
                        List<String> ll = new ArrayList<>(), game = new ArrayList<>();
                        collectDependencyRanges(p.identifier(), otherDeps(vv.deps()), byKey, ll, game);
                        if (!ll.isEmpty() || !game.isEmpty()) {
                            vv = new VariantVersion(vv.version(), vv.prerelease(), vv.deps(), ll, game, vv.games(), vv.modpack());
                            vChanged = true;
                        }
                    }
                    vvs.add(vv);
                }
                variants.add(vChanged ? new Variant(v.key(), v.packageArgument(), vvs) : v);
                changed |= vChanged;
            }
            if (changed) {
                out.add(new Package(p.identifier(), p.name(), p.description(), p.owner(), p.url(),
                        p.license(), p.licenseFamily(), p.tags(), p.side(), p.platform(), p.deps(),
                        p.stars(), p.downloads(), p.percentile(), p.heat(), p.updated(), p.created(),
                        p.requiredBy(), p.kinds(), p.modpack(), p.games(), p.versions(), variants,
                        p.preferredVariant(), p.readmes()));
            } else {
                out.add(p);
            }
        }
        return Collections.unmodifiableList(out);
    }

    private static Map<String, String> otherDeps(Map<String, String> deps) {
        Map<String, String> out = new LinkedHashMap<>();
        for (Map.Entry<String, String> e : deps.entrySet()) {
            String k = e.getKey();
            if (isLeviLamina(k) || SourceChecks.isGameDependencyKey(k)) continue;
            out.put(k, e.getValue());
        }
        return out;
    }

    private static void collectDependencyRanges(String self, Map<String, String> deps,
            Map<String, Package> byKey, List<String> ll, List<String> game) {
        final class Step {
            final String id, range;
            final int depth;

            Step(String id, String range, int depth) {
                this.id = id;
                this.range = range;
                this.depth = depth;
            }
        }
        Set<String> seen = new HashSet<>();
        seen.add(lookupKey(self));
        java.util.ArrayDeque<Step> queue = new java.util.ArrayDeque<>();
        for (Map.Entry<String, String> e : new TreeMap<>(deps).entrySet()) {
            if (seen.add(lookupKey(e.getKey()))) queue.add(new Step(e.getKey(), e.getValue(), 1));
        }
        while (!queue.isEmpty()) {
            Step n = queue.poll();
            Package dep = byKey.get(lookupKey(n.id));
            if (dep == null || dep.variants().isEmpty()) continue;
            Variant v = dep.variants().get(0);
            VariantVersion matched = null;
            for (VariantVersion vv : v.versions()) {
                if (Catalog.compatibleWithRanges(vv.version(), Collections.singletonList(n.range))) {
                    matched = vv;
                    break;
                }
            }
            if (matched == null) continue;
            if (!matched.loaderRanges().isEmpty() || !matched.gameRanges().isEmpty()) {
                for (String r : matched.loaderRanges()) if (!ll.contains(r)) ll.add(r);
                for (String r : matched.gameRanges()) if (!game.contains(r)) game.add(r);
                continue;
            }
            if (n.depth < MAX_INHERIT_DEPTH) {
                for (Map.Entry<String, String> e : new TreeMap<>(otherDeps(matched.deps())).entrySet()) {
                    if (seen.add(lookupKey(e.getKey()))) queue.add(new Step(e.getKey(), e.getValue(), n.depth + 1));
                }
            }
        }
    }

    private static List<String> computeKinds(CatalogWire.DetailDoc d, String id, boolean modpack) {
        List<String> kinds = new ArrayList<>();
        if (modpack) {
            kinds.add("modpack");
        } else {
            for (String k : distinctTrimmed(d.kinds)) {
                if ("mod".equals(k) || "addon".equals(k) || "world".equals(k) || "library".equals(k)) kinds.add(k);
            }
            if (kinds.isEmpty()) kinds.add("mod");
            if (!kinds.contains("library") && declaresLibrary(d, id)) kinds.add("library");
        }
        return kinds;
    }

    private static boolean isModpack(List<String> kinds) {
        return kinds != null && kinds.contains("modpack");
    }

    private static boolean declaresLibrary(CatalogWire.DetailDoc d, String id) {
        CatalogWire.VersionDoc latest = latestVersionDoc(d);
        if (latest != null && latest.variants != null) {
            for (List<CatalogWire.EntryDoc> entries : latest.variants.values()) {
                for (CatalogWire.EntryDoc e : CatalogWire.list(entries)) {
                    if (e != null && SourceChecks.declaresLibrary(null, e.deps)) return true;
                }
            }
        }
        return SourceChecks.declaresLibrary(id, null);
    }

    private static CatalogWire.VersionDoc latestVersionDoc(CatalogWire.DetailDoc d) {
        CatalogWire.VersionDoc latest = null;
        String want = d.latest == null ? "" : SourceChecks.trim(d.latest.version);
        for (CatalogWire.VersionDoc v : CatalogWire.list(d.versions)) {
            String s = v == null ? "" : SourceChecks.trim(v.version);
            if (s.isEmpty()) continue;
            if (latest == null) latest = v;
            if (!want.isEmpty() && s.equals(want)) return v;
        }
        return latest;
    }

    static Map<String, String> latestDeps(CatalogWire.DetailDoc d) {
        CatalogWire.VersionDoc latest = latestVersionDoc(d);
        Map<String, String> canonical = new HashMap<>();
        if (d.dependencies != null) {
            for (Map.Entry<String, CatalogWire.RefDoc> e : d.dependencies.entrySet()) {
                CatalogWire.RefDoc r = e.getValue();
                if (r != null && !SourceChecks.trim(r.id).isEmpty() && !SourceChecks.trim(r.url).isEmpty()) {
                    canonical.put(SourceChecks.key(e.getKey()), r.id.trim());
                }
            }
        }
        Map<String, List<String>> ranges = new TreeMap<>();
        if (latest != null && latest.variants != null) {
            for (List<CatalogWire.EntryDoc> entries : latest.variants.values()) {
                for (CatalogWire.EntryDoc e : CatalogWire.list(entries)) {
                    if (e == null || e.deps == null) continue;
                    for (Map.Entry<String, String> x : e.deps.entrySet()) {
                        String k = x.getKey();
                        int hash = k.indexOf('#');
                        String bare = SourceChecks.expandShort((hash < 0 ? k : k.substring(0, hash)).trim());
                        if (bare.isEmpty() || bare.startsWith("@")) continue;
                        String target = canonical.getOrDefault(SourceChecks.key(bare), bare);
                        if (target.equalsIgnoreCase(SourceChecks.trim(d.id))) continue;
                        List<String> list = ranges.computeIfAbsent(target, kk -> new ArrayList<>());
                        if (!list.contains(x.getValue())) list.add(x.getValue());
                    }
                }
            }
        }
        Map<String, String> out = new LinkedHashMap<>();
        for (Map.Entry<String, List<String>> e : ranges.entrySet()) out.put(e.getKey(), String.join(" || ", e.getValue()));
        return out;
    }

    static String licenseOf(String id, String license) {
        String[] parts = SourceChecks.key(id).split("/");
        String repo = parts.length >= 2 ? parts[parts.length - 2] + "/" + parts[parts.length - 1] : "";
        String o = LICENSE_OVERRIDES.get(repo);
        return o != null ? o : SourceChecks.trim(license);
    }

    private static List<String> distinctTrimmed(List<String> values) {
        Set<String> out = new LinkedHashSet<>();
        for (String v : CatalogWire.list(values)) {
            String t = SourceChecks.trim(v);
            if (!t.isEmpty()) out.add(t);
        }
        return new ArrayList<>(out);
    }

    static boolean isLeviLamina(String packageId) {
        return lookupKey(packageId).equals("github.com/liteldev/levilamina");
    }

    static String lookupKey(String v) {
        String s = SourceChecks.key(v).replaceFirst("(?i)^https?://", "");
        int at = s.indexOf('@');
        if (at >= 0) s = s.substring(0, at);
        int hash = s.indexOf('#');
        if (hash >= 0) s = s.substring(0, hash);
        List<String> parts = new ArrayList<>();
        for (String p : s.split("/")) if (!p.isEmpty()) parts.add(p);
        if (parts.size() == 2 && !parts.get(0).contains(".")) return "github.com/" + String.join("/", parts);
        if (parts.size() == 1 && !parts.get(0).contains(".") && !parts.get(0).startsWith("@")) {
            return SourceChecks.asciiLower(SourceChecks.LITELDEV_PREFIX) + parts.get(0);
        }
        return String.join("/", parts);
    }

    static String normalizeDetailId(String identifier) {
        String s = SourceChecks.trim(identifier);
        int at = s.lastIndexOf('@');
        if (at >= 0) s = s.substring(0, at).trim();
        int hash = s.indexOf('#');
        if (hash >= 0) s = s.substring(0, hash).trim();
        s = s.replaceFirst("(?i)^https?://", "");
        List<String> parts = new ArrayList<>();
        for (String p : s.split("/")) if (!p.isEmpty()) parts.add(p);
        if (parts.size() == 2 && !parts.get(0).contains(".")) return "github.com/" + parts.get(0) + "/" + parts.get(1);
        return s;
    }

    private static String normalizeHttpUrl(String raw) {
        HttpUrl u = HttpUrl.parse(SourceChecks.trim(raw));
        return u == null ? "" : u.toString();
    }

    private static String inferAuthor(String identifier) {
        List<String> parts = new ArrayList<>();
        for (String p : identifier.split("/")) if (!p.isEmpty()) parts.add(p);
        if (parts.size() >= 3 && parts.get(0).contains(".")) return parts.get(1);
        if (parts.size() >= 2) return parts.get(parts.size() - 2);
        return "";
    }

    private static String inferProjectUrl(String identifier) {
        String direct = normalizeHttpUrl(identifier);
        if (!direct.isEmpty()) return direct;
        List<String> parts = new ArrayList<>();
        for (String p : SourceChecks.trim(identifier).split("/")) if (!p.isEmpty()) parts.add(p);
        if (parts.size() < 2) return "";
        if (parts.size() == 2 && !parts.get(0).contains(".") && !parts.get(0).contains(":")) {
            return normalizeHttpUrl("https://github.com/" + parts.get(0) + "/" + parts.get(1));
        }
        return normalizeHttpUrl("https://" + String.join("/", parts));
    }

    static long parseTimestamp(String s) {
        String t = SourceChecks.trim(s);
        if (t.isEmpty()) return 0;
        try {
            return OffsetDateTime.parse(t).toInstant().toEpochMilli();
        } catch (DateTimeParseException ignored) {
        }
        try {
            return LocalDate.parse(t).atStartOfDay(ZoneOffset.UTC).toInstant().toEpochMilli();
        } catch (DateTimeParseException ignored) {
        }
        return 0;
    }
}

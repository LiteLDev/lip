package org.levimc.lip.internal.catalog;

import com.google.gson.Gson;
import com.google.gson.JsonElement;

import java.util.Collections;
import java.util.List;
import java.util.Map;

/**
 * Gson-mapped wire DTOs for levimc.org catalogue JSON files ({@code index.json}, {@code <id>/index.json})
 * and the on-disk catalogue cache ({@code catalog.v5.json}). Kept by META-INF/proguard/lip-sdk.pro.
 */
public final class CatalogWire {
    public static final Gson GSON = new Gson();

    private CatalogWire() {
    }

    public static <T> List<T> list(List<T> l) {
        return l == null ? Collections.emptyList() : l;
    }

    public static final class CacheDoc {
        public String fetchedAt;
        public List<DetailDoc> details;

        public CacheDoc() {
        }
    }

    public static final class IndexDoc {
        public List<ModDoc> mods;

        public IndexDoc() {
        }
    }

    public static final class ModDoc {
        public JsonElement id;
        public JsonElement description;
        public JsonElement side;
        public JsonElement platform;
        public JsonElement stars;
        public JsonElement downloads;
        public JsonElement kinds;

        public ModDoc() {
        }
    }

    public static final class DetailDoc {
        public String id;
        public String name;
        public String description;
        public String owner;
        public String url;
        public String logo;
        public String repository;
        public String license;
        public String updated;
        public String created;
        public double stars;
        public JsonElement downloads;
        public JsonElement requiredBy;
        public List<String> tags;
        public List<String> side;
        public List<String> platform;
        public List<String> kinds;
        public GamesDoc games;
        public LatestDoc latest;
        public Map<String, RefDoc> dependencies;
        public List<VersionDoc> versions;
        public List<ReadmeDoc> readmes;

        // Cached metadata from index.json
        public String catalogDescription;
        public Double catalogPercentile;
        public Long catalogHeat;
        public Boolean catalogModpack;

        public DetailDoc() {
        }
    }

    public static final class EntryDoc {
        public String side;
        public String platform;
        public Map<String, String> deps;

        public EntryDoc() {
        }
    }

    public static final class GamesDoc {
        public List<String> server;
        public List<String> client;

        public GamesDoc() {
        }
    }

    public static final class BuildsDoc {
        public List<String> client;

        public BuildsDoc() {
        }
    }

    public static final class VersionDoc {
        public String version;
        public Integer format;
        public String released;
        public GamesDoc games;
        public BuildsDoc builds;
        public Map<String, List<EntryDoc>> variants;

        public VersionDoc() {
        }
    }

    public static final class LatestDoc {
        public String version;
        public String variant;

        public LatestDoc() {
        }
    }

    public static final class RefDoc {
        public String id;
        public String name;
        public String owner;
        public String url;

        public RefDoc() {
        }
    }

    public static final class ReadmeDoc {
        public String file;
        public String lang;
        public String text;

        public ReadmeDoc() {
        }
    }
}

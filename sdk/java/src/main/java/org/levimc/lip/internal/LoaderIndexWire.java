package org.levimc.lip.internal;

import com.google.gson.Gson;

import java.util.Collections;
import java.util.List;
import java.util.Map;

/**
 * Minimal Gson-mapped wire DTOs for {@code https://levimc.org/api/v5/mods/github.com/LiteLDev/LeviLamina/index.json}
 * used only by {@code Engine.setup} / {@code Engine.planSetup} (protocol/lip-setup.1.scd, "The loader"; protocol/effects.yaml).
 * Kept by META-INF/proguard/lip-sdk.pro.
 */
public final class LoaderIndexWire {
    public static final Gson GSON = new Gson();

    private LoaderIndexWire() {
    }

    public static <T> List<T> list(List<T> l) {
        return l == null ? Collections.<T>emptyList() : l;
    }

    public static final class LoaderDoc {
        public String id;
        public List<VersionDoc> versions;

        public LoaderDoc() {
        }
    }

    public static final class VersionDoc {
        public String version;
        public GamesDoc games;
        public BuildsDoc builds;
        public Map<String, List<EntryDoc>> variants;

        public VersionDoc() {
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

    public static final class EntryDoc {
        public String side;
        public String platform;
        public Map<String, String> deps;

        public EntryDoc() {
        }
    }
}

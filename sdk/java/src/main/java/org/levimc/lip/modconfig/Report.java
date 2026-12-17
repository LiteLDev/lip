package org.levimc.lip.modconfig;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/** Schema evaluation report keyed by JSON Pointer (prot/lip-sdk.3.scd, "modconfig"). */
public final class Report {
    private final Map<String, String> titles;
    private final Map<String, String> descriptions;
    private final Map<String, List<Issue>> errors;

    Report() {
        this.titles = new HashMap<>();
        this.descriptions = new HashMap<>();
        this.errors = new LinkedHashMap<>();
    }

    public Report(Map<String, String> titles, Map<String, String> descriptions, Map<String, List<Issue>> errors) {
        this.titles = titles == null ? new HashMap<>() : new HashMap<>(titles);
        this.descriptions = descriptions == null ? new HashMap<>() : new HashMap<>(descriptions);
        this.errors = new LinkedHashMap<>();
        if (errors != null) {
            for (Map.Entry<String, List<Issue>> e : errors.entrySet()) {
                this.errors.put(e.getKey(), new ArrayList<>(e.getValue()));
            }
        }
    }

    public Map<String, String> titles() {
        return titles;
    }

    public Map<String, String> descriptions() {
        return descriptions;
    }

    public Map<String, List<Issue>> errors() {
        return errors;
    }

    static Report empty() {
        return new Report();
    }

    void add(String at, Issue issue) {
        errors.computeIfAbsent(at, k -> new ArrayList<>()).add(issue);
    }

    List<Issue> at(String location) {
        List<Issue> list = errors.get(location);
        return list == null ? new ArrayList<>() : list;
    }

    private static boolean within(String at, String location) {
        return at.equals(location) || at.startsWith(location + "/");
    }

    List<Issue> below(String location) {
        List<Issue> out = new ArrayList<>();
        for (Map.Entry<String, List<Issue>> e : errors.entrySet()) {
            if (within(e.getKey(), location)) out.addAll(e.getValue());
        }
        return out;
    }

    boolean hasErrorBelow(String location) {
        for (String at : errors.keySet()) {
            if (within(at, location)) return true;
        }
        return false;
    }

    String newErrorBelow(Report before, String location) {
        for (Map.Entry<String, List<Issue>> e : errors.entrySet()) {
            if (!within(e.getKey(), location)) continue;
            for (Issue issue : e.getValue()) {
                boolean found = false;
                for (Issue old : before.at(e.getKey())) {
                    if (old.key().equals(issue.key())) {
                        found = true;
                        break;
                    }
                }
                if (!found) return issue.message();
            }
        }
        return null;
    }
}

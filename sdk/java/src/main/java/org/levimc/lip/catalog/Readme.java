package org.levimc.lip.catalog;

import java.util.Objects;

/** A localized README of a mod (prot/lip-catalog.7.scd, "Members"). */
public final class Readme {
    private final String lang;
    private final String text;

    public Readme(String lang, String text) {
        this.lang = lang == null ? "" : lang;
        this.text = text == null ? "" : text;
    }

    public String lang() {
        return lang;
    }

    public String text() {
        return text;
    }

    @Override
    public boolean equals(Object o) {
        if (!(o instanceof Readme)) return false;
        Readme r = (Readme) o;
        return lang.equals(r.lang) && text.equals(r.text);
    }

    @Override
    public int hashCode() {
        return Objects.hash(lang, text);
    }
}

package org.levimc.lip.internal.engine;

import com.google.gson.JsonObject;

import org.levimc.lip.internal.pkgfile.PackageTemplates;

/** Templates of package files: {@link PackageTemplates}. */
final class Template {
    private Template() {
    }

    /** Renders {@code template} with the members of {@code vars} as variables. */
    static String render(String template, JsonObject vars) {
        return PackageTemplates.render(template, vars);
    }
}

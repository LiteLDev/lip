// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import com.google.gson.JsonElement;
import com.google.gson.JsonObject;

/**
 * Templates of package files (prot/lip.toml.5.scd, "Templates"): the subset of the Scriban language that package files
 * use, rendered as lip renders it.
 *
 * <ul>
 * <li>Text outside code blocks is copied as it is; {@code {%{ … }%}} is a raw block whose content is copied (with more {@code %}, as {@code {%%{ … }%%}}, it may hold {@code }%}}).</li>
 * <li>A code block {@code {{ … }}} (one that is not closed runs to the end of the template) has statements separated
 * by line breaks or {@code ;}, and {@code #} comments; whitespace control {@code {{-}}/{@code -}}} (all white space)
 * and {@code {{~}}/{@code ~}}} (spaces and tabs, and one line break after) works as in Scriban.</li>
 * <li>A statement is a variable ({@code name}; {@code $name} is always null), {@code true}, {@code false},
 * {@code null}, a string literal ({@code "…"}, {@code '…'}, {@code `…`}) or an integer, followed by any number of
 * {@code .member} and {@code [index]} accessors. Variables and members are looked up case-sensitively; a missing one
 * is null, which renders as ""; {@code size} of a string or an array is its length; arrays take negative indexes;
 * a member of null is an error. An object or an array renders as a Scriban literal ({@code {name: "N", x: [1]}});
 * a number as .NET's decimal of its literal does ({@code 1.50}, {@code 1e3} is {@code 1000}).</li>
 * </ul>
 *
 * Anything else (operators, pipes, functions, control flow, built-in objects) is rejected. Failures are
 * {@link IllegalArgumentException}.
 */
public final class PackageTemplates {
    private PackageTemplates() { throw new UnsupportedOperationException(); }

    /** {@code template} rendered with the members of {@code model} as variables. */
    public static String render(String template, JsonObject model) { throw new UnsupportedOperationException(); }

    /**
     * {@code value} with each string rendered as a template, with the members of {@code model} as variables:
     * how a package file is read (prot/lip.toml.5.scd, "Templates"), with its own top-level members as {@code model}.
     */
    public static JsonElement render(JsonElement value, JsonObject model) { throw new UnsupportedOperationException(); }

    /** A package file as written with its templates rendered, its top-level members as the variables. */
    public static JsonObject renderDocument(JsonObject written) { throw new UnsupportedOperationException(); }
}

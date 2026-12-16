// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.packagefile;

import java.util.function.Function;

/**
 * The user that {@link PackageFile#migrate} asks for the values that the package file needs and tells what it dropped
 * or converted with another meaning (prot/lip-compatibility.7.scd, "lip pkg migrate").
 */
public interface Asker {
    /**
     * Asks the user for a value until {@code validate} accepts the answer, trimmed, by returning null (it returns why
     * the answer is not valid otherwise), and returns it; null when the user cannot be asked, such as when standard
     * input or standard error is not a terminal.
     *
     * @param question what is asked for, as a noun phrase, such as "the platforms (RIDs, comma-separated) ...".
     */
    String askValid(String question, Function<String, String> validate);

    /** Tells the user a note: what was dropped or converted with another meaning, naming the field it comes from. */
    void note(String note);
}

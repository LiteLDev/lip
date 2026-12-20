package org.levimc.lip.packagefile;

import java.util.function.Function;

/**
 * The user that {@link PackageFile#migrate} asks for the values that the package file needs and tells what it dropped
 * or converted with another meaning (protocol/lip-compatibility.7.scd, "lip pkg migrate").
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

// The declarations of the lip SDK for Java. What they do is defined by protocol/lip-sdk.3.scd.
package org.levimc.lip.packagefile;

import java.util.function.Function;

/** User prompt interface for {@link PackageFile#migrate}. */
public interface Asker {
    String askValid(String question, Function<String, String> validate);

    void note(String note);
}

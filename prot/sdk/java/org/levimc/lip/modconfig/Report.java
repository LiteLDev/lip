// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.modconfig;

import java.util.List;
import java.util.Map;

/**
 * What the validation of a value against a schema gives at each location, a JSON Pointer ("" is the whole value):
 * the title and the description that the schema gives to the location, and the errors there.
 */
public final class Report {
    public Report() { throw new UnsupportedOperationException(); }

    /** One error of the validation of a value. */
    public static final class Issue {
        private Issue() { throw new UnsupportedOperationException(); }

        /** The keyword and the place in the schema that gave the error. */
        public String key() { throw new UnsupportedOperationException(); }

        public String message() { throw new UnsupportedOperationException(); }
    }

    public Map<String, String> titles() { throw new UnsupportedOperationException(); }

    public Map<String, String> descriptions() { throw new UnsupportedOperationException(); }

    public Map<String, List<Issue>> errors() { throw new UnsupportedOperationException(); }

    /** The report of a value that has no schema. */
    public static Report empty() { throw new UnsupportedOperationException(); }

    /** The errors at a location. */
    public List<Issue> at(String location) { throw new UnsupportedOperationException(); }

    /** The errors at a location and below it. */
    public List<Issue> below(String location) { throw new UnsupportedOperationException(); }

    /** Whether a location or one below it has an error. */
    public boolean hasErrorBelow(String location) { throw new UnsupportedOperationException(); }

    /**
     * The message of an error that this report gives at a location or below it, and {@code before} did not: why a
     * change there is not taken. Errors are the same when they are at the same place and have the same key.
     * Null when there is none.
     */
    public String newErrorBelow(Report before, String location) { throw new UnsupportedOperationException(); }
}

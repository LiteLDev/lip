// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.modconfig;

import java.util.List;
import java.util.Map;

/** Schema evaluation report keyed by JSON Pointer (prot/lip-sdk.3.scd, "modconfig"). */
public final class Report {
    public Report(Map<String, String> titles, Map<String, String> descriptions, Map<String, List<Issue>> errors) { throw new UnsupportedOperationException(); }

    public Map<String, String> titles() { throw new UnsupportedOperationException(); }

    public Map<String, String> descriptions() { throw new UnsupportedOperationException(); }

    public Map<String, List<Issue>> errors() { throw new UnsupportedOperationException(); }
}

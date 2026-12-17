// The normative public API of the lip SDK for Java (sdk/java): every item of prot/lip-sdk.3.scd is declared here, and
// no public item outside it is part of the API (prot/lip-protocol.7.scd). Behaviour is defined by the pages of prot/.
// A stub: interfaces and abstract declarations are as they are; concrete methods and constructors throw
// UnsupportedOperationException. A class has no constructors but those declared here.
package org.levimc.lip.catalog;

import java.util.List;
import java.util.Map;

/** A featured tag with its aliases and localized labels ("en", "zh-Hans", "zh-Hant"). */
public final class FeaturedTag {
    public FeaturedTag(String id, List<String> aliases, Map<String, String> labels) { throw new UnsupportedOperationException(); }

    public String id() { throw new UnsupportedOperationException(); }

    public List<String> aliases() { throw new UnsupportedOperationException(); }

    public Map<String, String> labels() { throw new UnsupportedOperationException(); }
}

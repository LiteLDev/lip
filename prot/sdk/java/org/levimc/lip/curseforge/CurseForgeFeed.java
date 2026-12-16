// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.curseforge;

import org.levimc.lip.LipException;
import org.levimc.lip.engine.Cancel;

/**
 * The projects of CurseForge that one search lists, in one order, read a page of the search API at a time
 * (prot/lip-tui.1.scd, "CurseForge"). A project is listed when it is of a class whose content a server uses
 * ({@link CurseForgeCatalog#CLASS_SLUGS}) and one of its latest files is installable. {@link CurseForgeCatalog#feed}
 * gives one. Safe for concurrent use.
 */
public final class CurseForgeFeed {
    private CurseForgeFeed() { throw new UnsupportedOperationException(); }

    /** How many projects a page of the search API has at most. */
    public static final int PAGE_SIZE = 50;

    /** How many projects the search API gives at most, from the first. */
    public static final int LIMIT = 10000;

    /** What was read. */
    public CurseForgeListing listing() { throw new UnsupportedOperationException(); }

    /** Whether a page is being read. */
    public boolean reading() { throw new UnsupportedOperationException(); }

    /**
     * Reads the next page, unless every one was; a call while a page is read waits for that one.
     *
     * @throws LipException {@code ERR_PKG_INDEX_UNAVAILABLE} when the page cannot be read (the next call reads it
     *                      again); {@code ERR_PKG_TASK_CANCELLED} when cancel fires
     */
    public void readNext(Cancel cancel) throws LipException { throw new UnsupportedOperationException(); }
}

// The normative public API of the lip SDK for Java (sdk/java): the public types and members that carry out what the
// clients of the SDKs of lip need, with every public type that their signatures reach; a public type or member of
// the SDK that prot/sdk/java/ does not declare is not part of its API (prot/lip-protocol.7.scd). Its behaviour is
// defined by the other pages of prot/.
// A stub: interfaces and abstract declarations are as they are; the concrete methods and constructors of classes
// throw UnsupportedOperationException. A class has no constructors but those declared here (no implicit default one),
// and a final field is declared without its initialisation unless its value is part of the API.
package org.levimc.lip.sources;

import java.io.IOException;
import java.io.InputStream;
import java.util.Collection;
import java.util.List;

import org.levimc.lip.engine.Cancel;
import org.levimc.lip.host.Reporter;

import okhttp3.OkHttpClient;

/**
 * A client of the git smart HTTP protocol version 2 (read-only, upload-pack), for the repositories of packages
 * (prot/lip-package.7.scd).
 * <p>
 * {@link #listTree} fetches one commit shallow and partial ({@code deepen 1}, {@code filter blob:none}), so that only
 * commits and trees are transferred; {@link #fetchBlobs} then fetches blobs by object id. A remote that does not
 * support both is not used, so a repository is never cloned in full. Packs are read as they arrive, with their
 * checksum and the ids of their objects checked.
 * <p>
 * Every call tries the GitHub proxy first (when one is given and the repository is a GitHub request,
 * prot/config.toml.5.scd, {@code github_proxy}) and then the original URL; nothing is retried otherwise. Every failure
 * names what the client was trying to do and with which server. The requests carry the User-Agent
 * {@link #DEFAULT_USER_AGENT} unless {@link #userAgent} gives another.
 * <p>
 * The file lists of commits and the blobs read are kept in an {@link ObjectCache} and read from it instead of the
 * remote. A client is safe for concurrent use.
 */
public final class GitRemoteClient {
    /** The User-Agent of the requests of a client whose {@link #userAgent} is not set. */
    public static final String DEFAULT_USER_AGENT = "git/2.0 (lip)";

    /** A reference of a repository. */
    public static final class Ref {
        /** Its full name, such as {@code refs/tags/v1.0.0}. */
        public String name() { throw new UnsupportedOperationException(); }

        /** The object it points to. */
        public String objectId() { throw new UnsupportedOperationException(); }

        /** For an annotated tag, the object that the tag points to; else null. */
        public String peeledObjectId() { throw new UnsupportedOperationException(); }

        public Ref(String name, String objectId, String peeledObjectId) { throw new UnsupportedOperationException(); }
    }

    /** A file of the tree of a commit. */
    public static final class TreeEntry {
        /** Its '/'-separated path relative to the root tree. */
        public String path() { throw new UnsupportedOperationException(); }

        /** The octal mode digits read as a decimal number, as git prints them: 100644, 100755 or 120000 (a link). */
        public int mode() { throw new UnsupportedOperationException(); }

        /** The object id of its blob. */
        public String objectId() { throw new UnsupportedOperationException(); }

        public TreeEntry(String path, int mode, String objectId) { throw new UnsupportedOperationException(); }

        /** Whether it is a regular file (perhaps executable) rather than a link. */
        public boolean isRegularFile() { throw new UnsupportedOperationException(); }
    }

    /** Receives a blob; {@code content} is readable only during the call. */
    public interface BlobConsumer {
        void accept(String objectId, InputStream content) throws IOException;
    }

    /**
     * A client that sends its requests with {@code http}, through {@code githubProxy} (a {@code github_proxy} value;
     * null or "" for none), keeping objects in {@code objects} ({@link ObjectCache#shared} when null).
     */
    public GitRemoteClient(OkHttpClient http, String githubProxy, ObjectCache objects) { throw new UnsupportedOperationException(); }

    /** Sets the User-Agent of the requests, such as {@code git/2.0 (LeviLauncher)}; null or "" restores the default. */
    public GitRemoteClient userAgent(String userAgent) { throw new UnsupportedOperationException(); }

    /** Sets where the progress of the packs received goes ({@code GIT_FETCH} in bytes). */
    public GitRemoteClient reporter(Reporter reporter) { throw new UnsupportedOperationException(); }

    /**
     * The references of the repository at {@code repoUrl} (an https URL, such as
     * {@code https://github.com/LiteLDev/LeviLamina.git}) whose names start with one of {@code refPrefixes}; an
     * annotated tag has its {@link Ref#peeledObjectId()}.
     */
    public List<Ref> listRefs(String repoUrl, List<String> refPrefixes, Cancel cancel) throws IOException { throw new UnsupportedOperationException(); }

    /**
     * The files of the tree of {@code commitish} (the object id of a commit, or of a tag of one) of the repository at
     * {@code repoUrl}, without the content of any blob: its regular files and links, in tree order. Submodules are
     * left out.
     */
    public List<TreeEntry> listTree(String repoUrl, String commitish, Cancel cancel) throws IOException { throw new UnsupportedOperationException(); }

    /**
     * Fetches the blobs {@code objectIds} of the repository at {@code repoUrl}, at once, and passes each to
     * {@code onBlob}, once per id, one after the other.
     */
    public void fetchBlobs(String repoUrl, Collection<String> objectIds, BlobConsumer onBlob, Cancel cancel) throws IOException { throw new UnsupportedOperationException(); }
}

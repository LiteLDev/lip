package org.levimc.lip.packagefile;

import java.util.ArrayList;
import java.util.List;

/** A variant of a {@link PackageDraft}: its name, "" for the default variant, and its entries. */
public final class VariantDraft {
    public String name = "";

    public List<EntryDraft> entries = new ArrayList<>();

    public VariantDraft() {
    }
}

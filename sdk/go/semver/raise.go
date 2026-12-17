package semver

// RaiseTo is the range of the versions of r from first on: each unbroken
// part of r that starts below first starts at first instead (inclusive),
// and one that ends below first is left out. ok is false when no part is
// left; changed is false when every part already started at first or
// later, and the range is then r itself (its text as written).
func (r Range) RaiseTo(first Version) (raised Range, changed, ok bool) {
	var parts []unbrokenRange
	for _, part := range r.ranges {
		if part.left.v != nil && part.left.v.Compare(first) >= 0 {
			parts = append(parts, part)
			continue
		}
		changed = true
		if part.right.v != nil {
			c := part.right.v.Compare(first)
			if c < 0 || (c == 0 && !part.right.inclusive) {
				continue
			}
		}
		f := first
		parts = append(parts, newUnbroken(bound{v: &f, inclusive: true}, part.right, part.includeAllPrerelease))
	}
	if len(parts) == 0 {
		return Range{}, changed, false
	}
	if !changed {
		return r, false, true
	}
	return newRange(parts), true, true
}

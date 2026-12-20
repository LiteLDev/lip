lip-cache(1)

# NAME

lip-cache - delete the cache

# SYNOPSIS

```
lip cache clean [-h | --help]
```

# DESCRIPTION

*lip cache clean* deletes the cache directory (*lip-userspace*(7)). Workspaces and the configuration are not affected.

# OPTIONS

No command-specific options beyond the common options of *lip*(1) (*-h*, *--help*).

# EXIT STATUS

See *lip*(1), EXIT STATUS.

# ENVIRONMENT

See *lip*(1), ENVIRONMENT, and *lip-userspace*(7) for the cache directory variables.

# FILES

- The cache directory: *lip-userspace*(7), "Cache".

# EXAMPLES

```
lip cache clean
```

# SEE ALSO

*lip*(1), *lip-userspace*(7)

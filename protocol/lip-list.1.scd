lip-list(1)

# NAME

lip-list - list the installed packages

# SYNOPSIS

```
lip list [--json] [-h | --help]
```

# DESCRIPTION

The result is the packages that the state file (*state.json*(5)) records; for a workspace without *.lip/state.json*, the state file that *lip-compatibility*(7), "tooth\_lock.json" derives for the side *"server"* and the platform *"win-x64"*, each as *<identity>@<version>*, the identity without a leading *levimc.internal/* (*lip*(1), "Output"), in installation order, in two groups: the explicitly installed packages, then the dependency packages. *lip list* changes nothing.

# OPTIONS

- *--json*: The result is written as JSON (*lip*(1), "Output"), each identity in full, as a JSON object with exactly these members:

	```
	{ "ExplicitInstalled": ["<identity>@<version>", ...], "ImplicitInstalled": ["<identity>@<version>", ...] }
	```

# EXIT STATUS

See *lip*(1), EXIT STATUS.

# ENVIRONMENT

See *lip*(1), ENVIRONMENT.

# FILES

- *.lip/state.json* in the workspace: *state.json*(5).

# EXAMPLES

```
lip list
lip list --json
```

# SEE ALSO

*lip*(1), *state.json*(5)

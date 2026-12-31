lip-uninstall(1)

# NAME

lip-uninstall - uninstall packages from the workspace

# SYNOPSIS

```
lip uninstall <PACKAGES>... [--accept-rosetta-license] [--no-hooks] [-y | --yes] [-n | --dry-run] [-h | --help]
```

# DESCRIPTION

Each of *<PACKAGES>* names installed packages; it is not a package argument. It names the installed packages that match it by the first of these rules that matches any installed package:

. The identity of the package, or that identity without a leading *levimc.internal/* (*lip*(1), "Output"), equals the operand.
. The source of the package equals the operand made into a source as a package argument is (*lip*(1), "Package arguments"), with the locations compared ASCII case-insensitively. An operand without a variant matches every variant, and an operand without a ref matches every ref.

When an operand names no installed package, the command fails.

Every named package must be explicitly installed; otherwise the command fails. The named packages stop being explicitly installed. Each package that no remaining explicitly installed package needs is uninstalled; the others stay installed. Which packages are needed is decided from the state file, without reading the network, unless a dependency has no installed package that satisfies it (*lip-workspace*(7), "Operations").

## The game

The loader (*lip-setup*(1), "Terms") is uninstalled as any other package. The game is not a package, and *lip uninstall* never uninstalls it (*lip-workspace*(7), "The game"): the game, its files and its record in the state file stay, also when every package is uninstalled. An operand that, made into a source as a package argument is, has the location *github.com/LiteLDev/minecraft* or *github.com/LiteLDev/bds*, compared ASCII case-insensitively, names no installed package, and the command fails.

# OPTIONS

- *--accept-rosetta-license*: The user accepts the license of Rosetta 2, so that preparing the system installs Rosetta 2 without asking (*lip-workspace*(7), "System dependencies").
- *--no-hooks*: The operation runs no hook command (*lip-workspace*(7), "Confirming hook commands").
- *-y*, *--yes*: *lip* does not ask whether to run hook commands that need a confirmation, and runs them (*lip-workspace*(7), "Confirming hook commands"). It answers no other question.
- *-n*, *--dry-run*: A dry run (*lip*(1), "Dry run"). The messages name the packages that the operation would uninstall or mark no longer explicitly installed.

# EXIT STATUS

See *lip*(1), EXIT STATUS.

# ENVIRONMENT

See *lip*(1), ENVIRONMENT.

# FILES

- *.lip/state.json*, *.lip/journal*, *.lip/lock* and the owned files in the workspace: *lip-workspace*(7).

# EXAMPLES

```
lip uninstall LeviOptimize
lip uninstall --dry-run LeviOptimize
```

# SEE ALSO

*lip*(1), *lip-install*(1), *lip-setup*(1), *lip-workspace*(7)

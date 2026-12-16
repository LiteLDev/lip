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

When an operand names neither an installed package nor the game ("The game" below), the command fails.

Every named package must be explicitly installed; otherwise the command fails. The named packages stop being explicitly installed. Each package that no remaining explicitly installed package needs is uninstalled; the others stay installed.

## The game

The loader (*lip-setup*(1), "Terms") is uninstalled as any other package. The game is not a package: an operand that, made into a source as a package argument is, has the location *github.com/LiteLDev/minecraft* or *github.com/LiteLDev/bds*, compared ASCII case-insensitively, names the game, when the workspace has one, and no package. The game that an operand names is uninstalled after the packages, by *lip*, its game provider (*lip-workspace*(7), "The game"; *lip-package*(7), "The server"); when a package that stays installed has a game dependency, the command fails before anything changes. A workspace whose game is uninstalled has no game.

# OPTIONS

- *--accept-rosetta-license*: The user accepts the license of Rosetta 2, so that preparing the system installs Rosetta 2 without asking (*lip-workspace*(7), "System dependencies").
- *--no-hooks*: The operation runs no hook command (*lip-workspace*(7), "Confirming hook commands").
- *-y*, *--yes*: *lip* does not ask whether to run hook commands that need a confirmation, and runs them (*lip-workspace*(7), "Confirming hook commands"). It answers no other question.
- *-n*, *--dry-run*: A dry run (*lip*(1), "Dry run"). The messages name the packages that the operation would uninstall or mark no longer explicitly installed, and the game that it would uninstall.

# SEE ALSO

*lip*(1), *lip-install*(1), *lip-setup*(1), *lip-workspace*(7)

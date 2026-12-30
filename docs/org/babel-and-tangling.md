# Babel and tangling

## Execute source blocks

```powershell
Invoke-DotOrgBabel -Path ~/org/build.org
org-babel -Name greet -Language python -UpdateResults
```

`Invoke-DotOrgBabel` (alias `org-babel`) runs `#+BEGIN_SRC` blocks in `dotscript` / `dotshell`, `sh` / `bash`, `nix`, and `python`. Filter with `-Name` or `-Language`. `-UpdateResults` writes or replaces the following `#+RESULTS:` block.

Header arguments recognized by the parser include `:tangle`, `:results`, `:var`, `:mkdirp`, and `:tangle-mode`. `#+NAME:` labels a block so later calls can target it.

The executor is isolated behind `IBabelExecutor`, so unit tests run offline with a mock.

## Tangle literate files

```powershell
Export-DotOrgTangle -Path ~/org/dotfiles.org
tangle ~/org
```

`Export-DotOrgTangle` (alias `tangle`) extracts every `#+BEGIN_SRC ... :tangle <path>` block and writes the combined code to the target path. Relative tangle paths resolve against the `.org` file. `:mkdirp yes` creates parent directories. `:tangle-mode` applies Unix file modes when the host supports them.

This is the intended path for managing NixOS dotfiles as Org files:

```org
#+BEGIN_SRC nix :tangle ~/.config/dotshell/profile.ds :mkdirp yes
# user profile
#+END_SRC
```

Both cmdlets support `-WhatIf`.

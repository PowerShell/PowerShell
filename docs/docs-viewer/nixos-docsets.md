# NixOS docsets

Declare Dash/Zeal docsets in the system or Home Manager configuration so they appear under `/run/current-system/sw/share/dotshell/docsets` and on `DOTSHELL_DOCSET_PATH`.

## Package a docset

`lib.mkDotDocset` installs a fetched archive or a local `.docset` directory to `$out/share/dotshell/docsets/<Name>.docset`:

```nix
{ pkgs, ... }:
let
  mkDotDocset = (dotshell.lib.mkDotDocset pkgs).mkDotDocset;
in
{
  programs.dotshell.docs.docsets = [
    (mkDotDocset {
      name = "Nix";
      url = "https://example.com/Nix.tgz";
      hash = "sha256-AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";
    })
    (mkDotDocset {
      name = "Example";
      src = ./docsets/Example.docset;
    })
  ];
}
```

You can scrape a site first, then package the generated bundle:

```powershell
New-DotDocset -Url https://docs.example.com/guide/ -Name Example -OutputPath ./docsets
```

```nix
mkDotDocset {
  name = "Example";
  src = ./docsets/Example.docset;
}
```

## `programs.dotshell.docs`

| Option | Default | Meaning |
| --- | --- | --- |
| `enable` | `true` | Keep `DotShell.Docs` available and link system docsets |
| `docsets` | `[ ]` | Packages produced by `mkDotDocset` or equivalent |
| `extraFeedUrls` | `[ ]` | Extra catalog feeds for `Find-DotDocset` |

```nix
programs.dotshell = {
  enable = true;
  docs = {
    enable = true;
    extraFeedUrls = [ "https://example.com/feeds/internal.xml" ];
    docsets = [ /* mkDotDocset packages */ ];
  };
};
```

The NixOS module adds `/share/dotshell/docsets` to `environment.pathsToLink` and installs `sqlite` so `docSet.dsidx` queries work.

## Hardened hosts

```nix
programs.dotshell.nixIntegration.allowImperativeInstall = false;
```

`Install-DotDocset`, `Uninstall-DotDocset`, and `New-DotDocset` without `-OutputPath` then fail. Generate bundles with `-OutputPath` and declare them in `programs.dotshell.docs.docsets`.

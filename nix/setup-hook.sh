# Dot Shell package setup hook.
# When a Dot Shell package is added to buildInputs or a devShell, append its
# module directory to DOTSHELL_MODULE_PATH and expose runtimeDeps on PATH.

addDotShellModulePath () {
    local pkg="$1"

    if [ -d "$pkg/share/dotshell/Modules" ]; then
        addToSearchPath DOTSHELL_MODULE_PATH "$pkg/share/dotshell/Modules"
    fi

    if [ -d "$pkg/share/dotshell/runtime-deps" ]; then
        local dep
        for dep in "$pkg/share/dotshell/runtime-deps/"*; do
            if [ -d "$dep/bin" ]; then
                addToSearchPath PATH "$dep/bin"
            fi
        done
    fi
}

addEnvHooks "$hostOffset" addDotShellModulePath

# Copyright (c) Microsoft Corporation.
# Licensed under the MIT License.

# The suite runs under the Pester 4.x restored by the CI harness as well as Pester 5.
# Both provide BeforeAll, AfterAll and Set-ItResult.
$PSDefaultParameterValues = $PSDefaultParameterValues.Clone()
if ($IsWindows) {
    # The service cmdlets are only compiled on Unix. The cloned dictionary keeps the
    # setting local to this file: it is set during discovery and would otherwise be
    # inherited by the files that run later.
    $PSDefaultParameterValues["it:skip"] = $true
}

# The helpers are defined in the script scope so that It blocks find them under both
# Pester versions.
function script:Reset-ServiceShim {
    [CmdletBinding(SupportsShouldProcess)]
    param(
        [string]$Stdout = "",
        [string]$UnitFilesStdout = "",
        [string]$DependencyStdout = "",
        [string]$ShowStdout = "",
        [string]$ShowTable = "",
        [string]$DescriptionStdout = "",
        [string]$RcListStdout = "",
        [string]$Stderr = "",
        [int]$ExitCode = 0,
        [string]$Domain = "",
        [string]$FailManager = "",
        [string]$FailMessage = "The manager is not running.",
        [switch]$PolkitAuthorized,
        [string]$Denial = "",
        [switch]$ShowFails,
        [string]$StatusExit = "",
        [string]$OperationStdout = "",
        [string]$Linger = "",
        [switch]$FailList,
        [string]$StatusSilent = "",
        [switch]$Relaunch,
        [switch]$QueryFails,
        [string]$LaterStdout = "",
        [string]$DescriptionDelay = "",
        [string]$GoneAfter = "",
        [string]$QueryHang = "",
        [string]$ListHang = "",
        [string]$PipeHolder = "",
        [string]$VanishOn = "",
        [switch]$TemplateFails,
        [switch]$Vanish
    )

    if (-not $PSCmdlet.ShouldProcess("service manager shim invocation log and environment", "Reset shim state")) {
        return
    }

    $env:PS_SERVICE_SHIM_STDOUT = $Stdout
    $env:PS_SERVICE_SHIM_UF_STDOUT = $UnitFilesStdout
    $env:PS_SERVICE_SHIM_DEP_STDOUT = $DependencyStdout
    $env:PS_SERVICE_SHIM_SHOW_STDOUT = $ShowStdout
    $env:PS_SERVICE_SHIM_SHOW_TABLE = $ShowTable
    $env:PS_SERVICE_SHIM_DESC_STDOUT = $DescriptionStdout
    $env:PS_SERVICE_SHIM_RC_LIST_STDOUT = $RcListStdout
    $env:PS_SERVICE_SHIM_STDERR = $Stderr
    $env:PS_SERVICE_SHIM_EXITCODE = "$ExitCode"
    $env:PS_SERVICE_SHIM_ENUM_FAILS = ""
    $env:PS_SERVICE_SHIM_FAIL_MANAGER = $FailManager
    $env:PS_SERVICE_SHIM_FAIL_MESSAGE = $FailMessage
    $env:PS_SERVICE_SHIM_POLKIT = if ($PolkitAuthorized) { "1" } else { "" }
    $env:PS_SERVICE_SHIM_DENIAL = $Denial
    $env:PS_SERVICE_SHIM_SHOW_FAILS = if ($ShowFails) { "1" } else { "" }
    $env:PS_SERVICE_SHIM_STATUS_EXIT = $StatusExit
    $env:PS_SERVICE_SHIM_OP_STDOUT = $OperationStdout
    $env:PS_SERVICE_SHIM_LINGER = $Linger
    $env:PS_SERVICE_SHIM_LIST_FAILS = if ($FailList) { "1" } else { "" }
    $env:PS_SERVICE_SHIM_STATUS_SILENT = $StatusSilent
    $env:PS_SERVICE_SHIM_RELAUNCH = if ($Relaunch) { "1" } else { "" }
    $env:PS_SERVICE_SHIM_QUERY_FAILS = if ($QueryFails) { "1" } else { "" }
    $env:PS_SERVICE_SHIM_LATER_STDOUT = $LaterStdout
    $env:PS_SERVICE_SHIM_DESC_DELAY = $DescriptionDelay
    $env:PS_SERVICE_SHIM_GONE_AFTER = $GoneAfter
    $env:PS_SERVICE_SHIM_QUERY_HANG = $QueryHang
    $env:PS_SERVICE_SHIM_LIST_HANG = $ListHang
    $env:PS_SERVICE_SHIM_PIPE_HOLDER = $PipeHolder
    $env:PS_SERVICE_SHIM_VANISH_ON = $VanishOn
    $env:PS_SERVICE_SHIM_TEMPLATE_FAILS = if ($TemplateFails) { "1" } else { "" }
    $env:PS_SERVICE_SHIM_VANISH = if ($Vanish) { "1" } else { "" }

    # the launchd domain of the caller as 'launchctl managername' reports it: the system
    # domain for root, the GUI session otherwise
    $env:PS_SERVICE_SHIM_DOMAIN = if ($Domain) { $Domain } elseif ($script:isRoot) { "System" } else { "Aqua" }
    foreach ($file in $script:logFile, "$script:logFile.sudo", "$script:logFile.locale", "$script:logFile.linger",
        "$script:logFile.lists", "$script:logFile.describing", "$script:logFile.nonmsg", "$script:logFile.colors",
        "$script:logFile.queued") {
        if (Test-Path $file) {
            Remove-Item $file -Force
        }
    }
}

function script:Get-InvocationLog {
    if (Test-Path $script:logFile) {
        # the unary comma preserves the array when the file has a single line
        return , @(Get-Content $script:logFile)
    }

    return , @()
}

function script:Test-SkipAsRoot {
    param([string]$Because)

    # The root flag is established in BeforeAll, after the tests were already created,
    # so 'It -Skip' can't use it; the test requests the skip when it runs instead.
    if ($script:isRoot) {
        Set-ItResult -Skipped -Because $Because
    }

    return $script:isRoot
}

function script:Get-HostInitScripts {
    # The scripts of sysvinit on this host, which are its services: the executable files of
    # the directory the service wrapper runs them from. Their names alone are read.
    [string[]]$scripts = @(Get-ChildItem "/etc/rc.d/init.d", "/etc/init.d" -File -ErrorAction SilentlyContinue |
        Where-Object { ($_.UnixFileMode -band 0x49) -ne 0 } | ForEach-Object { $_.Name } | Select-Object -Unique)
    if ($scripts.Length -lt 2) {
        return $null
    }

    [Array]::Sort($scripts, [StringComparer]::Ordinal)
    return ,$scripts
}

Describe "Unix Service cmdlets" -Tags "CI" {
    BeforeAll {
        if ($IsWindows) {
            return
        }

        $script:isRoot = ([int](& id -u)) -eq 0
        $script:uid = "$(& id -u)"
        $script:shimDir = Join-Path ([System.IO.Path]::GetTempPath()) "pwsh-service-shims-$([guid]::NewGuid().ToString('N'))"
        $script:utilityDir = Join-Path $script:shimDir "util"
        $script:emptyDir = Join-Path $script:shimDir "empty"
        $script:logFile = Join-Path $script:shimDir "invocations.log"
        $script:originalPath = $env:PATH

        New-Item -ItemType Directory -Path $script:shimDir -Force | Out-Null
        New-Item -ItemType Directory -Path $script:utilityDir -Force | Out-Null
        New-Item -ItemType Directory -Path $script:emptyDir -Force | Out-Null

        # The shim uses '/bin/bash' directly (not '/usr/bin/env bash') and only bash
        # built-ins, so that it also works when PATH is restricted to the shim directory.
        # Enumeration commands always exit 0 unless PS_SERVICE_SHIM_ENUM_FAILS is set, so
        # that operation failures can be tested independently of service enumeration.
        $managerShimBody = @'
#!/bin/bash
printf '%s\n' "$*" >> "$PS_SERVICE_SHIM_LOG"
# A manager command can be made to disappear once it answered, as one does that is uninstalled
# while a pipeline runs: the next one isn't found on PATH.
command="$1"
trap 'vanish_if_asked' EXIT
# a manager can be made to fail, like one that is installed but not running; several can be
case " $PS_SERVICE_SHIM_FAIL_MANAGER " in
    *" ${0##*/} "*) printf '%s\n' "${PS_SERVICE_SHIM_FAIL_MESSAGE:-not running}" >&2; exit 1 ;;
esac
# 'launchctl kill' only sends the signal. A job that needs a moment to go keeps its process
# for the next few listings, as many as PS_SERVICE_SHIM_LINGER says.
if [ "$1" = "kill" ] && [ -n "$PS_SERVICE_SHIM_LINGER" ]; then
    printf '%s' "$PS_SERVICE_SHIM_LINGER" > "$PS_SERVICE_SHIM_LOG.linger"
fi
# systemd asks polkit whether the user may change a service: that is denied for a user
# who is neither root nor elevated, unless a polkit rule allows it
case "$1" in
    start|stop|restart)
        # the locale for messages each command that changes a service ran with: the cmdlets
        # fix it where they read the wording of a failure
        printf '%s\n' "${LC_MESSAGES:-unset}" >> "$PS_SERVICE_SHIM_LOG.locale"
        # and the rest of the locale it ran with: two of the categories LC_ALL stands in for
        printf 'LC_CTYPE=%s\nLC_COLLATE=%s\n' "${LC_CTYPE:-unset}" "${LC_COLLATE:-unset}" >> "$PS_SERVICE_SHIM_LOG.nonmsg"
        # 'stop --no-block' only queues the stop: the unit is going down at the next look at
        # it, and down after that. The marker says so once, and is spent by that look.
        if [ "$1" = "stop" ] && [ "$3" = "--no-block" ]; then printf '1' > "$PS_SERVICE_SHIM_LOG.queued"; fi
        if [ "$EUID" -ne 0 ] && [ -z "$PS_SERVICE_SHIM_ELEVATED" ] && [ -z "$PS_SERVICE_SHIM_POLKIT" ]; then
            # the wording is that of systemd 259
            printf 'Failed to %s %s: %s\n' "$1" "$4" "${PS_SERVICE_SHIM_DENIAL:-Access denied as the requested operation requires interactive authentication. However, interactive authentication has not been enabled by the calling program.}" >&2
            exit 1
        fi
        # what a command that changes a service writes to standard output, when it has
        # something to say there
        if [ -n "$PS_SERVICE_SHIM_OP_STDOUT" ]; then
            printf '%s' "$PS_SERVICE_SHIM_OP_STDOUT"
            if [ -n "$PS_SERVICE_SHIM_STDERR" ]; then printf '%s' "$PS_SERVICE_SHIM_STDERR" >&2; fi
            exit "${PS_SERVICE_SHIM_EXITCODE:-0}"
        fi ;;
esac
# 'launchctl list' reflects what was started and stopped, like launchd does
# What a job is once the process it was asked to give up is gone: started again by launchd,
# with another process, when it has KeepAlive; not running otherwise; not listed at all
# when it was unloaded with its process.
emit_without_process() {
    if [ -n "$PS_SERVICE_SHIM_VANISH" ]; then
        return
    elif [ -n "$PS_SERVICE_SHIM_RELAUNCH" ]; then
        printf '456\t0\t%s\n' "$1"
    else
        printf -- '-\t0\t%s\n' "$1"
    fi
}
emit_list() {
    local tab=$'\t' line label state entry
    while IFS= read -r line; do
        label="${line#*"$tab"}"
        label="${label#*"$tab"}"
        if [ -z "$label" ] || [ "$label" = "$line" ]; then
            printf '%s\n' "$line"
            continue
        fi
        state=""
        while IFS= read -r entry; do
            case "$entry" in
                "kickstart "*"/$label"|"kickstart -k "*"/$label") state="running" ;;
                "kill SIGTERM "*"/$label") state="stopped" ;;
            esac
        done < "$PS_SERVICE_SHIM_LOG"
        case "$state" in
            running) printf '123\t0\t%s\n' "$label" ;;
            stopped)
                # The count of listings the job lingers through is in a file, which is only
                # emptied when they're over: bash has no built-in to remove one.
                if [ -s "$PS_SERVICE_SHIM_LOG.linger" ]; then
                    # the job was asked to terminate, but keeps its process for a few more listings
                    read -r left < "$PS_SERVICE_SHIM_LOG.linger"
                    if [ "${left:-0}" -gt 0 ]; then
                        printf '%s' "$((left - 1))" > "$PS_SERVICE_SHIM_LOG.linger"
                        printf '123\t0\t%s\n' "$label"
                    else
                        : > "$PS_SERVICE_SHIM_LOG.linger"
                        emit_without_process "$label"
                    fi
                else
                    emit_without_process "$label"
                fi ;;
            *) printf '%s\n' "$line" ;;
        esac
    done
}
# a query for a single unit is answered the way systemctl does: from the enumeration
# tables and from what has been started or stopped
# What was started or stopped since, the way the manager reports it: 'active running' or
# 'inactive dead' for the unit, and nothing when neither happened.
unit_state() {
    local unit="$1" line state=""
    # a stop that was only queued: the unit is going down at the next look at it, and down
    # after that
    if [ -f "$PS_SERVICE_SHIM_LOG.queued" ]; then
        read -r queued < "$PS_SERVICE_SHIM_LOG.queued"
        if [ "$queued" = "1" ]; then
            printf '0' > "$PS_SERVICE_SHIM_LOG.queued"
            printf 'deactivating stop'
            return
        fi
    fi
    while IFS= read -r line; do
        case "$line" in
            "start --no-ask-password -- $unit"|"restart --no-ask-password -- $unit") state="active running" ;;
            "stop --no-ask-password -- $unit") state="inactive dead" ;;
        esac
    done < "$PS_SERVICE_SHIM_LOG"
    printf '%s' "$state"
}
# How many listings were made. Only built-ins are used: the tests restrict PATH. mapfile would
# be shorter, but the bash of macOS is 3.2 and has none.
listing_count() {
    local lines=0
    [ -f "$PS_SERVICE_SHIM_LOG.lists" ] && while IFS= read -r; do lines=$((lines + 1)); done < "$PS_SERVICE_SHIM_LOG.lists"
    echo "$lines"
}
# The table of units: the one given, or, when a second one is given for later, that one
# from the given listing on. So a unit can come into being while a pipeline runs.
unit_table() {
    if [ -n "$PS_SERVICE_SHIM_LATER_STDOUT" ] && [ "$(listing_count)" -ge "$1" ]; then
        printf '%s' "$PS_SERVICE_SHIM_LATER_STDOUT"
    else
        printf '%s' "$PS_SERVICE_SHIM_STDOUT"
    fi
}
# 'systemctl list-units' reports the units as the manager knows them, so like the real one
# its table reflects what was started or stopped since
list_units() {
    local line unit load active sub rest state table
    table="$(unit_table 1)"
    [ -n "$PS_SERVICE_SHIM_LATER_STDOUT" ] && echo x >> "$PS_SERVICE_SHIM_LOG.lists"
    set -f
    while IFS= read -r line; do
        [ -z "$line" ] && continue
        set -- $line
        unit="$1"; load="$2"; active="$3"; sub="$4"; shift 4; rest="$*"
        state="$(unit_state "$unit")"
        if [ -n "$state" ]; then active="${state% *}"; sub="${state#* }"; fi
        printf '%s %s %s %s%s\n' "$unit" "$load" "$active" "$sub" "${rest:+ $rest}"
    done <<< "$table"
    set +f
}
# The units a query answers from are those of the enumeration, or PS_SERVICE_SHIM_SHOW_TABLE
# when it is given: systemd's listings can be made to fail while its unit queries still
# answer, and the listing that answers in their place is another manager's. In that table a
# line '<unit> alias <unit>' makes the first unit an alias of the second, which the query
# reports in its place: a listing doesn't show aliases, a query for one does.
emit_unit() {
    local unit="$1" load="" active="" sub="" description="" filestate="" line state table
    # a transient unit is collected once it did what it was for, and isn't known from then on
    case " $PS_SERVICE_SHIM_GONE_AFTER " in
        *" $unit "*)
            if [ "$(unit_state "$unit")" = "active running" ]; then
                printf 'LoadState=not-found\nId=%s\nActiveState=inactive\nSubState=dead\nDescription=%s\nUnitFileState=\n' "$unit" "$unit"
                return 0
            fi ;;
    esac
    table="$(unit_table 2)"
    if [ -n "$PS_SERVICE_SHIM_SHOW_TABLE" ]; then
        table="$PS_SERVICE_SHIM_SHOW_TABLE"
        while IFS= read -r line; do
            set -- $line
            if [ "$1" = "$unit" ] && [ "$2" = "alias" ]; then unit="$3"; break; fi
        done <<< "$table"
    fi
    while IFS= read -r line; do
        set -- $line
        if [ "$1" = "$unit" ]; then load="$2"; active="$3"; sub="$4"; shift 4; description="$*"; fi
    done <<< "$table"
    while IFS= read -r line; do
        set -- $line
        if [ "$1" = "$unit" ]; then filestate="$2"; fi
    done <<< "$PS_SERVICE_SHIM_UF_STDOUT"
    [ "$filestate" = "alias" ] && filestate=""
    # an instance of an installed template is known from the template alone, also when it was
    # never loaded: asked about, it is reported loaded, without a unit file state of its own
    if [ -z "$load" ] && [ -z "$filestate" ]; then
        case "$unit" in
            *@*)
                base="${unit%.service}"
                template="${base%@*}@.service"
                while IFS= read -r line; do
                    set -- $line
                    if [ "$1" = "$template" ]; then load="loaded"; active="inactive"; sub="dead"; description="$unit"; fi
                done <<< "$PS_SERVICE_SHIM_UF_STDOUT" ;;
        esac
    fi
    if [ -z "$load" ] && [ -n "$filestate" ]; then load="loaded"; fi
    state="$(unit_state "$unit")"
    if [ -n "$state" ]; then active="${state% *}"; sub="${state#* }"; fi
    if [ -z "$load" ]; then
        # the manager reports a unit it doesn't know by its load state, and exits 0
        printf 'LoadState=not-found\nId=%s\nActiveState=inactive\nSubState=dead\nDescription=%s\nUnitFileState=\n' "$unit" "$unit"
        return 0
    fi
    printf 'LoadState=%s\nId=%s\nActiveState=%s\nSubState=%s\nDescription=%s\nUnitFileState=%s\n' "$load" "$unit" "${active:-inactive}" "${sub:-dead}" "$description" "$filestate"
}
# The state of a SysV service: the one the table of '--status-all' gives it, with what was
# started or stopped since. A script without a 'status' action ('?') can't report a state.
sysv_state() {
    local service="$1" line state=""
    # the state characters '+' and '?' are not to be taken for file name patterns
    set -f
    while IFS= read -r line; do
        set -- $line
        if [ "$1" = "[" ] && [ "$4" = "$service" ]; then state="$2"
        elif [ "$1" = "$service" ]; then
            # what the script's status action said, as Red Hat's wrapper passes it on
            case "$line" in
                "$service (pid"*) state="+" ;;
                "$service is stopped"|"$service dead but"*) state="-" ;;
                "$service status unknown"*) state="?" ;;
            esac
        fi
    done <<< "$PS_SERVICE_SHIM_STDERR"
    set +f
    if [ "$state" != "?" ]; then
        while IFS= read -r line; do
            case "$line" in
                "$service start"*|"$service restart"*) state="+" ;;
                "$service stop"*) state="-" ;;
            esac
        done < "$PS_SERVICE_SHIM_LOG"
    fi
    printf '%s' "$state"
}
# Whether the listing has the service in the way Debian's wrapper lists it, in brackets
sysv_in_brackets() {
    local service="$1" line found=""
    set -f
    while IFS= read -r line; do
        set -- $line
        if [ "$1" = "[" ] && [ "$4" = "$service" ]; then found=1; fi
    done <<< "$PS_SERVICE_SHIM_STDERR"
    set +f
    [ -n "$found" ]
}
# Makes the command disappear once it answered the command asked for
vanish_if_asked() {
    if [ -n "$PS_SERVICE_SHIM_VANISH_ON" ] && [ "$command" = "$PS_SERVICE_SHIM_VANISH_ON" ]; then
        chmod -x "$0"
    fi
}
# 'service <name> status' answers the way an init script does. A script without a 'status'
# action answers with its usage, and the wrapper knows no service without a script.
sysv_status() {
    local service="$1" code
    # a status action that exits 0 without a word
    case " $PS_SERVICE_SHIM_STATUS_SILENT " in
        *" $service "*) exit 0 ;;
    esac
    # a status action that ends with another exit code, in the wording Red Hat's helper has
    # for them: 1 and 2 for a service that is dead with its pid file or lock file left
    # behind, 4 for one it can't tell about for want of the rights
    case " $PS_SERVICE_SHIM_STATUS_EXIT " in
        *" $service="*)
            code="${PS_SERVICE_SHIM_STATUS_EXIT#*"$service="}"
            code="${code%% *}"
            case "$code" in
                1) printf '%s dead but pid file exists\n' "$service" >&2 ;;
                2) printf '%s dead but subsys locked\n' "$service" >&2 ;;
                *) printf '%s status unknown due to insufficient privileges.\n' "$service" >&2 ;;
            esac
            exit "$code" ;;
    esac
    case "$(sysv_state "$service")" in
        "+")
            if sysv_in_brackets "$service"; then printf '%s is running\n' "$service"
            else printf '%s (pid  1234) is running...\n' "$service"; fi
            exit 0 ;;
        -)
            if sysv_in_brackets "$service"; then printf '%s is not running\n' "$service" >&2
            else printf '%s is stopped\n' "$service" >&2; fi
            exit 3 ;;
        "?") printf 'Usage: /etc/init.d/%s {start|stop|status|restart}\n' "$service" >&2; exit 1 ;;
        *) printf '%s: unrecognized service\n' "$service" >&2; exit 1 ;;
    esac
}
# 'service --status-all' runs the status action of every installed script, so like the real
# one its table reflects what was started or stopped since
sysv_table() {
    local line rest
    set -f
    while IFS= read -r line; do
        set -- $line
        if [ "$1" = "[" ] && [ -n "$4" ]; then
            rest="${line#*] }"
            printf '[ %s ]  %s\n' "$(sysv_state "$4")" "${rest# }"
        else
            printf '%s\n' "$line"
        fi
    done <<< "$PS_SERVICE_SHIM_STDERR"
    set +f
}
if [ "${0##*/}" = "service" ] && [ "$1" != "--status-all" ] && [ "$2" = "status" ]; then
    # the locale for messages the status query ran with: the cmdlets fix it where they read
    # the wording
    printf '%s\n' "${LC_MESSAGES:-unset}" >> "$PS_SERVICE_SHIM_LOG.locale"
    sysv_status "$1"
fi
if [ "$1" = "--status-all" ]; then
    # the locale the listing ran with: what the scripts say is read, so the cmdlets fix it
    printf '%s\n' "${LC_MESSAGES:-unset}" >> "$PS_SERVICE_SHIM_LOG.locale"
    sysv_table >&2
    # an enumeration command: it exits 0 unless the enumeration is made to fail
    code="${PS_SERVICE_SHIM_EXITCODE:-0}"
    if [ -z "$PS_SERVICE_SHIM_ENUM_FAILS" ]; then code=0; fi
    exit "$code"
fi
case "$1" in
    # systemd's listings can be made to fail while its unit queries still answer
    list-unit-files) stdout="$PS_SERVICE_SHIM_UF_STDOUT"; enum=1; [ -n "$PS_SERVICE_SHIM_LIST_FAILS" ] && { stdout=""; fail=1; } ;;
    show)
        enum=1
        case "$*" in
            *LoadState*)
                if [ -n "$PS_SERVICE_SHIM_SHOW_FAILS" ]; then
                    # the manager doesn't answer: no properties, and the exit code says so
                    enum=""
                elif [ -n "$PS_SERVICE_SHIM_ENUM_FAILS" ]; then
                    # a manager that is down doesn't answer this one either
                    :
                elif [ -n "$PS_SERVICE_SHIM_SHOW_STDOUT" ]; then
                    stdout="$PS_SERVICE_SHIM_SHOW_STDOUT"
                else
                    # a template, 'getty@.service', is no unit the manager knows: asked about
                    # one, it fails instead of reporting a load state
                    if [ -n "$PS_SERVICE_SHIM_TEMPLATE_FAILS" ]; then
                        case "${!#}" in
                            *@.service) printf 'Unit %s not found.\n' "${!#}" >&2; exit 1 ;;
                        esac
                    fi
                    # a manager that takes a while to answer a query
                    if [ -n "$PS_SERVICE_SHIM_QUERY_HANG" ]; then sleep "$PS_SERVICE_SHIM_QUERY_HANG"; fi
                    # the unit name follows '--'. Like the real manager, a unit that doesn't
                    # exist is reported by its load state, not failed.
                    emit_unit "${!#}"
                    # a child that keeps the pipes of the command open for a while after it exited
                    if [ -n "$PS_SERVICE_SHIM_PIPE_HOLDER" ]; then sleep "$PS_SERVICE_SHIM_PIPE_HOLDER" & fi
                    exit 0
                fi ;;
            *Description*)
                if [ -n "$PS_SERVICE_SHIM_DESC_DELAY" ]; then
                    # a lookup that takes a while, so that another reader can come across it
                    : > "$PS_SERVICE_SHIM_LOG.describing"
                    sleep "$PS_SERVICE_SHIM_DESC_DELAY"
                fi
                stdout="$PS_SERVICE_SHIM_DESC_STDOUT" ;;
            *) stdout="$PS_SERVICE_SHIM_DEP_STDOUT"; [ -n "$PS_SERVICE_SHIM_QUERY_FAILS" ] && fail=1 ;;
        esac ;;
    managername) printf '%s\n' "${PS_SERVICE_SHIM_DOMAIN:-System}"; exit 0 ;;
    --list) stdout="$PS_SERVICE_SHIM_RC_LIST_STDOUT"; enum=1 ;;
    list-units) stdout="$(list_units)"; enum=1; [ -n "$PS_SERVICE_SHIM_LIST_FAILS" ] && { stdout=""; fail=1; } ;;
    list|--all) stdout="$PS_SERVICE_SHIM_STDOUT"; enum=1; [ "$1" = "list" ] && [ -n "$PS_SERVICE_SHIM_LIST_HANG" ] && sleep "$PS_SERVICE_SHIM_LIST_HANG" ;;
    *) stdout="$PS_SERVICE_SHIM_STDOUT" ;;
esac
# systemctl colors what it prints when SYSTEMD_COLORS=1, also into a pipe, with the color
# right around the word. What it was given is recorded with every command.
printf 'SYSTEMD_COLORS=%s\n' "${SYSTEMD_COLORS:-unset}" >> "$PS_SERVICE_SHIM_LOG.colors"
color_unit_file_states() {
    local line red=$'\033[1;31m' reset=$'\033[0m'
    while IFS= read -r line; do
        set -- $line
        if [ $# -ge 2 ] && [ "$2" = "masked" ]; then line="$1 ${red}masked${reset} ${*:3}"; fi
        printf '%s\n' "$line"
    done
}
if [ "${SYSTEMD_COLORS:-0}" = "1" ] && [ "$1" = "list-unit-files" ] && [ -n "$stdout" ]; then
    stdout="$(color_unit_file_states <<< "$stdout")"
fi
if [ "$1" = "list" ] && [ -n "$stdout" ]; then
    emit_list <<< "$stdout"
else
    if [ -n "$stdout" ]; then printf '%s' "$stdout"; fi
fi
if [ -n "$PS_SERVICE_SHIM_STDERR" ]; then printf '%s' "$PS_SERVICE_SHIM_STDERR" >&2; fi
code="${PS_SERVICE_SHIM_EXITCODE:-0}"
if [ "${fail:-0}" = "1" ]; then
    # made to fail: with the exit code given, unless that is none or 0
    code="${PS_SERVICE_SHIM_EXITCODE:-1}"
    [ "$code" = "0" ] && code=1
elif [ "$enum" = "1" ] && [ -z "$PS_SERVICE_SHIM_ENUM_FAILS" ]; then
    code=0
fi
exit "$code"
'@

        $sudoShimBody = @'
#!/bin/bash
# The locale is recorded: the cmdlets start sudo with an English one for messages, and
# leave the rest of the locale to the user.
{
    printf 'LC_MESSAGES=%s\n' "${LC_MESSAGES:-unset}"
    printf 'LANGUAGE=%s\n' "${LANGUAGE:-unset}"
    printf 'LC_ALL=%s\n' "${LC_ALL:-unset}"
    printf 'LANG=%s\n' "${LANG:-unset}"
} > "$PS_SERVICE_SHIM_LOG.sudo"
printf '%s\n' "$*" >> "$PS_SERVICE_SHIM_LOG"
export PS_SERVICE_SHIM_ELEVATED=1
# the command goes by its name, so that it is looked up on PATH the way sudo would
exec "${@:2}"
'@

        $env:PS_SERVICE_SHIM_LOG = $script:logFile

        foreach ($name in "systemctl", "launchctl", "service", "rc-service", "rc-status") {
            $shimPath = Join-Path $script:shimDir $name
            Set-Content -Path $shimPath -Value ($managerShimBody -replace "`r", "")
            $null = & chmod +x $shimPath

            # Fail the setup when a shim cannot be executed (for example on a 'noexec'
            # mount). Otherwise manager discovery could fall through to the host's real
            # service manager and an elevated test run would modify real services.
            try {
                & $shimPath setup-probe 2>&1 | Out-Null
            } catch {
                throw "The service manager shim '$shimPath' is not executable: $_"
            }

            if ($LASTEXITCODE -ne 0) {
                throw "The service manager shim '$shimPath' is not executable (exit code $LASTEXITCODE)."
            }
        }

        $sudoPath = Join-Path $script:shimDir "sudo"
        Set-Content -Path $sudoPath -Value ($sudoShimBody -replace "`r", "")
        $null = & chmod +x $sudoPath

        # The tests must never reach the host's service manager or sudo, so PATH only
        # contains the shim directory and the few utility commands the shims and tests need.
        foreach ($utility in "chmod", "sleep") {
            $source = (Get-Command $utility -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
            $null = & ln -s $source (Join-Path $script:utilityDir $utility)
        }

        $script:testPath = "$script:shimDir$([System.IO.Path]::PathSeparator)$script:utilityDir"
        $env:PATH = $script:testPath
    }

    AfterAll {
        if ($script:originalPath) {
            $env:PATH = $script:originalPath
        }

        foreach ($variable in "PS_SERVICE_SHIM_LOG", "PS_SERVICE_SHIM_STDOUT", "PS_SERVICE_SHIM_UF_STDOUT",
            "PS_SERVICE_SHIM_DEP_STDOUT", "PS_SERVICE_SHIM_SHOW_STDOUT", "PS_SERVICE_SHIM_DESC_STDOUT",
            "PS_SERVICE_SHIM_RC_LIST_STDOUT", "PS_SERVICE_SHIM_STDERR", "PS_SERVICE_SHIM_EXITCODE",
            "PS_SERVICE_SHIM_ENUM_FAILS", "PS_SERVICE_SHIM_FAIL_MANAGER", "PS_SERVICE_SHIM_FAIL_MESSAGE",
            "PS_SERVICE_SHIM_DOMAIN", "PS_SERVICE_SHIM_POLKIT", "PS_SERVICE_SHIM_DENIAL", "PS_SERVICE_SHIM_SHOW_FAILS",
            "PS_SERVICE_SHIM_STATUS_EXIT", "PS_SERVICE_SHIM_OP_STDOUT", "PS_SERVICE_SHIM_LINGER",
            "PS_SERVICE_SHIM_LIST_FAILS", "PS_SERVICE_SHIM_STATUS_SILENT", "PS_SERVICE_SHIM_RELAUNCH",
            "PS_SERVICE_SHIM_QUERY_FAILS", "PS_SERVICE_SHIM_LATER_STDOUT", "PS_SERVICE_SHIM_DESC_DELAY",
            "PS_SERVICE_SHIM_SHOW_TABLE", "PS_SERVICE_SHIM_VANISH", "PS_SERVICE_SHIM_GONE_AFTER",
            "PS_SERVICE_SHIM_QUERY_HANG", "PS_SERVICE_SHIM_TEMPLATE_FAILS", "PS_SERVICE_SHIM_LIST_HANG",
            "PS_SERVICE_SHIM_PIPE_HOLDER", "PS_SERVICE_SHIM_VANISH_ON") {
            Remove-Item "Env:\$variable" -ErrorAction SilentlyContinue
        }

        if ($script:shimDir -and (Test-Path $script:shimDir)) {
            Remove-Item $script:shimDir -Recurse -Force -ErrorAction SilentlyContinue
        }
    }

    BeforeEach {
        Reset-ServiceShim
        if ($script:testPath) {
            $env:PATH = $script:testPath
        }
    }

    Context "systemd (systemctl)" {
        It "Get-Service enumerates units with status, start type and description" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon`nfoo.service loaded inactive dead Foo service`nfailed.service loaded failed failed Failed service`nreloading.service loaded reloading reloading Reload service`nrefreshing.service loaded refreshing refreshing Refresh service`ntemplate@.service loaded active running Template unit" `
                -UnitFilesStdout "sshd.service enabled enabled`nfoo.service disabled enabled`nmasked.service masked enabled`nsshd-alias.service alias enabled"

            $services = Get-Service

            $sshd = $services | Where-Object { $_.Name -eq "sshd" }
            $sshd | Should -Not -BeNullOrEmpty
            $sshd.DisplayName | Should -Be "OpenSSH server daemon"
            $sshd.Status.ToString() | Should -Be "Running"
            $sshd.StartType.ToString() | Should -Be "Automatic"
            $sshd.UnitFileState | Should -Be "enabled"
            $sshd.SubState | Should -Be "running"

            # the default display property set is attached through PSStandardMembers
            $sshd.PSObject.Members["PSStandardMembers"] | Should -Not -BeNullOrEmpty

            $foo = $services | Where-Object { $_.Name -eq "foo" }
            $foo.Status.ToString() | Should -Be "Stopped"
            $foo.StartType.ToString() | Should -Be "Manual"

            # template units are not real services
            $services.Name | Should -Not -Contain "template@"

            # failed units are enumerated and reported as stopped
            $failed = $services | Where-Object { $_.Name -eq "failed" }
            $failed.Status.ToString() | Should -Be "Stopped"
            $failed.SubState | Should -Be "failed"

            # a unit reloading its configuration is still running, and so is one refreshing itself
            $reloading = $services | Where-Object { $_.Name -eq "reloading" }
            $reloading.Status.ToString() | Should -Be "Running"
            ($services | Where-Object { $_.Name -eq "refreshing" }).Status.ToString() | Should -Be "Running"

            # masked services come from list-unit-files only
            $masked = $services | Where-Object { $_.Name -eq "masked" }
            $masked.StartType.ToString() | Should -Be "Disabled"

            # an alias unit file is another name for a unit, not a service of its own
            $services.Name | Should -Not -Contain "sshd-alias"

            $log = Get-InvocationLog
            $log[0] | Should -Be "list-units --type=service --all --plain --no-legend --no-pager"
            $log[1] | Should -Be "list-unit-files --type=service --no-legend --no-pager"
        }

        It "Get-Service finds a single service by name with or without the unit suffix" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" -UnitFilesStdout "sshd.service enabled enabled"

            (Get-Service -Name "sshd").Name | Should -Be "sshd"
            (Get-Service -Name "sshd.service").Name | Should -Be "sshd"

            # case-insensitive matches resolve to the canonical native name, so that
            # subsequent operations target the service systemd actually knows about
            (Get-Service -Name "SSHD").Name | Should -Be "sshd"
        }

        It "Get-Service resolves an alias unit name to the unit it refers to" {
            Reset-ServiceShim -Stdout "ssh.service loaded active running OpenSSH server daemon" `
                -UnitFilesStdout "ssh.service enabled enabled`nsshd.service alias enabled" `
                -ShowStdout "Id=ssh.service`nLoadState=loaded`nActiveState=active`nSubState=running`nDescription=OpenSSH server daemon`nUnitFileState=enabled"

            # 'sshd.service' is an alias of 'ssh.service': looking it up yields the
            # target's live state instead of a separate stopped service. The properties
            # are read by key, in whatever order the manager reports them.
            $alias = Get-Service -Name "sshd"
            $alias.Name | Should -Be "ssh"
            $alias.Status.ToString() | Should -Be "Running"

            # the start type comes from the unit file state the query reports
            $alias.StartType.ToString() | Should -Be "Automatic"
        }

        It "an alias resolves to the unit it refers to, not to a differently cased name" {
            Reset-ServiceShim -Stdout "bar.service loaded active running Bar`nFOO.service loaded active running Upper" `
                -UnitFilesStdout "foo.service alias enabled" `
                -ShowStdout "Id=bar.service`nLoadState=loaded`nActiveState=active`nSubState=running`nDescription=Bar"

            # 'foo.service' is an alias of 'bar.service', and 'FOO.service' is a different unit:
            # the exact unit is resolved before a differently cased name is considered
            (Get-Service -Name "foo").Name | Should -Be "bar"
        }

        It "Get-Service finds a template instance that was never loaded" {
            Reset-ServiceShim -UnitFilesStdout "worker@.service enabled enabled" `
                -ShowStdout "LoadState=loaded`nId=worker@one.service`nActiveState=inactive`nSubState=dead`nDescription=Worker`nUnitFileState="

            # template units aren't listed as services, and neither are their not-yet-loaded
            # instances; the manager is asked about the instance itself
            $service = Get-Service -Name "worker@one"
            $service.Name | Should -Be "worker@one"
            $service.Status.ToString() | Should -Be "Stopped"
            $service.DisplayName | Should -Be "Worker"

            # An instance of a template has no unit file state of its own, so no start type is reported for it.
            $service.StartType | Should -Be $null

            # so it can be started on the first try
            Start-Service -Name "worker@one"
            (Get-InvocationLog)[-1] | Should -Be "start --no-ask-password -- worker@one.service"
        }

        It "a unit that only the query knows looks like the enumerated services" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" `
                -ShowStdout "LoadState=loaded`nId=worker@one.service`nActiveState=inactive`nSubState=dead`nDescription=Worker`nUnitFileState="

            # The enumeration knows other services, but not this instance of a template: it
            # comes from the unit query alone, and is to have the default display set too.
            $service = Get-Service -Name "worker@one"
            $service.Name | Should -Be "worker@one"
            $service.PSObject.Members["PSStandardMembers"] | Should -Not -BeNullOrEmpty
        }

        It "a transient unit has no start type" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" `
                -ShowStdout "LoadState=loaded`nId=run-1234.service`nActiveState=active`nSubState=running`nDescription=Transient unit`nUnitFileState=transient"

            # A transient unit exists for this run alone. It doesn't start at boot, and the
            # manager's state for it says so, while it still says what the unit is.
            $service = Get-Service -Name "run-1234"
            $service.StartType | Should -Be $null
            $service.UnitFileState | Should -Be "transient"
        }

        It "a unit whose name ends in the unit suffix keeps its identity" {
            Reset-ServiceShim -Stdout "foo.service.service loaded active running Double`nfoo.service loaded active running Single"

            $double = Get-Service -Name "foo.service.service"
            $double.Name | Should -Be "foo.service"
            $double.DisplayName | Should -Be "Double"

            # bringing it up to date must ask about 'foo.service.service', not about the
            # different unit 'foo.service'
            $double | Stop-Service
            $log = Get-InvocationLog
            $log | Should -Contain "stop --no-ask-password -- foo.service.service"
            @($log | Where-Object { $_ -match "^(stop --no-ask-password -- )?foo\.service$" }).Count | Should -Be 0
        }

        It "a stale service object is never resolved to a differently suffixed unit" {
            Reset-ServiceShim -Stdout "foo.service.service loaded active running Double`nfoo.service loaded active running Single"
            $saved = Get-Service -Name "foo.service.service"
            $saved.Name | Should -Be "foo.service"

            # 'foo.service.service' is gone, and only the distinct 'foo.service' is left
            Reset-ServiceShim -Stdout "foo.service loaded active running Single"
            $output = @($saved | Stop-Service -PassThru -ErrorVariable stopErrors -ErrorAction SilentlyContinue)

            # stopping it fails, and nothing is stopped in its place
            $output.Count | Should -Be 0
            @($stopErrors).Count | Should -Be 1
            $stopErrors[0].FullyQualifiedErrorId | Should -Be "CouldNotStopService,Microsoft.PowerShell.Commands.StopServiceCommand"
            $log = Get-InvocationLog
            @($log | Where-Object { $_ -match "^(stop|kill|restart) " }).Count | Should -Be 0
        }

        It "-Exclude keeps a service whose name ends in the unit suffix" {
            Reset-ServiceShim -Stdout "foo.service.service loaded active running Double"
            $service = Get-Service -Name "foo.service.service"

            # The pattern is the service's own name. Read as a pattern for a unit name and
            # left without the suffix, it would stand for another service.
            $output = @(Stop-Service -InputObject $service -Exclude $service.Name -PassThru)
            $output.Count | Should -Be 0
            @((Get-InvocationLog) | Where-Object { $_ -match "stop --no-ask-password" }).Count | Should -Be 0
        }

        It "-Include and -Exclude with an exact name mean what -Name means" {
            Reset-ServiceShim -Stdout "foo.service.service loaded active running Double`nfoo.service loaded active running Single"

            # Both exist: the service 'foo.service', and the one whose unit is 'foo.service'.
            # An exact name means the first, as it does for -Name.
            Stop-Service -Name * -Include foo.service
            $log = Get-InvocationLog
            @($log | Where-Object { $_ -match "stop --no-ask-password -- foo\.service\.service$" }).Count | Should -BeGreaterThan 0
            @($log | Where-Object { $_ -match "stop --no-ask-password -- foo\.service$" }).Count | Should -Be 0

            # Only the unit 'foo.service' exists, and the name means that one.
            Reset-ServiceShim -Stdout "foo.service loaded active running Single"
            Stop-Service -Name * -Exclude foo.service
            @((Get-InvocationLog) | Where-Object { $_ -match "stop --no-ask-password" }).Count | Should -Be 0
        }

        It "-Exclude with an alias name excludes the service, as -Name resolves it" {
            # Each unit's query is answered for that unit: the state of a service is asked for
            # again before it's stopped.
            Reset-ServiceShim -Stdout "ssh.service loaded active running OpenSSH server daemon`ncron.service loaded active running Cron" `
                -UnitFilesStdout "ssh.service enabled enabled`nsshd.service alias enabled" `
                -ShowTable "ssh.service loaded active running OpenSSH server daemon`ncron.service loaded active running Cron`nsshd.service alias ssh.service"

            # 'sshd.service' is an alias of 'ssh.service'. A user who keeps the daemon of
            # the session they are in from being stopped by its other name is kept.
            Stop-Service -Name * -Exclude sshd

            $log = Get-InvocationLog
            @($log | Where-Object { $_ -match "stop --no-ask-password -- ssh\.service$" }).Count | Should -Be 0
            @($log | Where-Object { $_ -match "stop --no-ask-password -- cron\.service$" }).Count | Should -BeGreaterThan 0
        }

        It "-Exclude with an exact name goes before a differently cased one, as -Name does" {
            Reset-ServiceShim -Stdout "FOO.service.service loaded active running Upper`nfoo.service loaded active running Single"

            # Unit names are case-sensitive: there is no service 'foo.service', only 'FOO.service'.
            # So the name means the unit 'foo.service', whose service is 'foo', as -Name does.
            Stop-Service -Name * -Exclude foo.service

            $log = Get-InvocationLog
            @($log | Where-Object { $_ -match "stop --no-ask-password -- foo\.service$" }).Count | Should -Be 0
            @($log | Where-Object { $_ -match "stop --no-ask-password -- FOO\.service\.service$" }).Count | Should -BeGreaterThan 0
        }

        It "-Exclude with an alias name is resolved by the manager of the saved object" {
            Reset-ServiceShim -Stdout "ssh.service loaded active running OpenSSH server daemon" `
                -UnitFilesStdout "ssh.service enabled enabled`nsshd.service alias enabled"
            $saved = Get-Service -Name "ssh"

            # From here on systemd's listings fail and launchd answers, so the cmdlet's
            # enumeration is launchd's, while systemd's unit queries still answer.
            Reset-ServiceShim -Stdout "PID`tStatus`tLabel`n123`t0`tcom.example.running" `
                -ShowStdout "LoadState=loaded`nId=ssh.service`nActiveState=active`nSubState=running`nDescription=OpenSSH server daemon`nUnitFileState=enabled" -FailList

            # The alias is resolved all the same, by the manager of the object.
            Stop-Service -InputObject $saved -Exclude sshd
            @((Get-InvocationLog) | Where-Object { $_ -match "stop --no-ask-password -- ssh\.service$" }).Count | Should -Be 0
        }

        It "a literal filter is resolved again for every record" {
            # 'b' isn't there while the first record is handled, and is while the second one is.
            Reset-ServiceShim -Stdout "a.service loaded active running A" -LaterStdout "a.service loaded inactive dead A`nb.service loaded active running B"

            'a', 'b' | Stop-Service -Exclude b -ErrorAction Stop

            # 'b' named nothing at the first record. At the second, the enumeration is taken
            # again for the name, and the filter sees the service as well.
            $log = Get-InvocationLog
            @($log | Where-Object { $_ -match "stop --no-ask-password -- a\.service$" }).Count | Should -BeGreaterThan 0
            @($log | Where-Object { $_ -match "stop --no-ask-password -- b\.service$" }).Count | Should -Be 0
        }

        It "an alias that is pointed elsewhere while a pipeline runs is asked about again" {
            $units = "a.service loaded active running A`nb.service loaded active running B"
            Reset-ServiceShim -Stdout $units -ShowTable "$units`nx.service alias a.service"
            $saved = Get-Service a, b

            # Between the two records the alias comes to lead to 'b' rather than to 'a'.
            # What the manager says about an alias goes by the record, so 'b' is kept as
            # well, as '-Exclude x' means.
            $saved | ForEach-Object {
                if ($_.Name -eq "b") { $env:PS_SERVICE_SHIM_SHOW_TABLE = "$units`nx.service alias b.service" }
                $_
            } | Stop-Service -Exclude x -ErrorAction Stop

            $log = Get-InvocationLog
            @($log | Where-Object { $_ -match " -- x\.service$" }).Count | Should -Be 2
            @($log | Where-Object { $_ -match "^stop --no-ask-password -- [ab]\.service$" }).Count | Should -Be 0
        }

        It "an alias that comes into being while a pipeline runs is asked about again" {
            $units = "a.service loaded active running A`nb.service loaded active running B"
            # systemd authorizes the user, so each stop is one command, whoever runs it.
            Reset-ServiceShim -Stdout $units -ShowTable $units -PolkitAuthorized
            $saved = Get-Service a, b

            # 'x' leads nowhere while the first record is handled, and to 'b' while the
            # second one is: a miss isn't kept for the records that follow.
            $saved | ForEach-Object {
                if ($_.Name -eq "b") { $env:PS_SERVICE_SHIM_SHOW_TABLE = "$units`nx.service alias b.service" }
                $_
            } | Stop-Service -Exclude x -ErrorAction Stop

            $log = Get-InvocationLog
            @($log | Where-Object { $_ -match " -- x\.service$" }).Count | Should -Be 2
            @($log | Where-Object { $_ -eq "stop --no-ask-password -- a.service" }).Count | Should -Be 1
            @($log | Where-Object { $_ -eq "stop --no-ask-password -- b.service" }).Count | Should -Be 0
        }

        It "an exact literal names the service of that name before the one of that unit, also without a listing" {
            $units = "foo.service.service loaded active running Double`nfoo.service loaded active running Single"
            Reset-ServiceShim -Stdout $units
            $double = Get-Service -Name "foo.service.service"
            $single = Get-Service -Name "foo"

            # From here on systemd's listings fail and launchd answers, so the cmdlet's
            # enumeration has no systemd service, while systemd's unit queries still answer.
            # systemd authorizes the user, so each stop is one command, whoever runs it.
            Reset-ServiceShim -Stdout "PID`tStatus`tLabel`n-`t0`tcom.example.job" -ShowTable $units -FailList -PolkitAuthorized

            # One service is named 'foo.service', the other has the unit of that name. An
            # exact name means the first, as it does with a listing and for -Name, so that
            # one alone is kept from being stopped.
            $double, $single | Stop-Service -Exclude foo.service -ErrorAction Stop

            $log = Get-InvocationLog
            @($log | Where-Object { $_ -eq "stop --no-ask-password -- foo.service.service" }).Count | Should -Be 0
            @($log | Where-Object { $_ -eq "stop --no-ask-password -- foo.service" }).Count | Should -Be 1
        }

        It "a name that an earlier record's listing matched without its unit suffix is resolved again" {
            $first = "foo.service loaded active running Single"
            $both = "foo.service.service loaded active running Double`nfoo.service loaded active running Single"
            Reset-ServiceShim -Stdout $first -PolkitAuthorized

            # The service 'foo.service', of the unit 'foo.service.service', is installed while
            # the pipeline runs. 'foo.service' means that one from then on, as -Name resolves it.
            @('first', 'second') | ForEach-Object {
                if ($_ -ceq 'second') { $env:PS_SERVICE_SHIM_STDOUT = $both }
                'foo.service'
            } | Stop-Service -ErrorAction Stop

            $log = Get-InvocationLog
            @($log | Where-Object { $_ -cmatch "^stop --no-ask-password -- foo\.service$" }).Count | Should -Be 1
            @($log | Where-Object { $_ -cmatch "^stop --no-ask-password -- foo\.service\.service$" }).Count | Should -Be 1
        }

        It "a piped name whose unit came to lead to another one is resolved again, not reported missing" {
            $units = "bar.service loaded active running Bar`nfoo.service loaded active running Foo"
            Reset-ServiceShim -Stdout $units -ShowTable $units -PolkitAuthorized

            # Between the two records, 'foo.service' is turned into an alias of 'bar.service'.
            @('first', 'second') | ForEach-Object {
                if ($_ -ceq 'second') {
                    $env:PS_SERVICE_SHIM_STDOUT = "bar.service loaded active running Bar"
                    $env:PS_SERVICE_SHIM_SHOW_TABLE = "bar.service loaded active running Bar`nfoo.service alias bar.service"
                }
                'foo'
            } | Stop-Service -ErrorAction Stop

            # A name isn't kept to the service an earlier record knew: it leads to 'bar' now.
            $log = Get-InvocationLog
            @($log | Where-Object { $_ -cmatch "^stop --no-ask-password -- foo\.service$" }).Count | Should -Be 1
            @($log | Where-Object { $_ -cmatch "^stop --no-ask-password -- bar\.service$" }).Count | Should -Be 1
        }

        It "a unit that came to be an alias between records is asked about, not taken from an earlier listing" {
            $units = "a.service loaded active running A`nbar.service loaded active running Bar`nfoo.service loaded active running Foo"
            Reset-ServiceShim -Stdout $units -ShowTable $units -PolkitAuthorized
            $saved = Get-Service a, bar

            # Between the two records, 'foo.service' comes to lead to 'bar.service'. A filter
            # for 'foo' is asked about the unit for the record, and so keeps 'bar'.
            $saved | ForEach-Object {
                if ($_.Name -ceq "bar") {
                    $env:PS_SERVICE_SHIM_SHOW_TABLE = "a.service loaded active running A`nbar.service loaded active running Bar`nfoo.service alias bar.service"
                }
                $_
            } | Stop-Service -Exclude foo -ErrorAction Stop

            $log = Get-InvocationLog
            @($log | Where-Object { $_ -cmatch "^stop --no-ask-password -- a\.service$" }).Count | Should -Be 1
            @($log | Where-Object { $_ -cmatch "^stop --no-ask-password -- bar\.service$" }).Count | Should -Be 0
        }

        It "a literal of another case names one service, the one -Name gives" {
            # No unit is 'foo.service'; two differ from it by case only.
            Reset-ServiceShim -Stdout "FOO.service loaded active running Upper`nFoo.service loaded active running Mixed" -PolkitAuthorized
            (Get-Service -Name "foo").Name | Should -Be "FOO"

            Stop-Service -Name * -Include foo -ErrorAction Stop

            $log = Get-InvocationLog
            @($log | Where-Object { $_ -cmatch "^stop --no-ask-password -- FOO\.service$" }).Count | Should -Be 1
            @($log | Where-Object { $_ -cmatch "^stop --no-ask-password -- Foo\.service$" }).Count | Should -Be 0
        }

        It "a literal with the unit suffix doesn't name an instance a template can provide in its place" {
            # 'worker@.service' is installed and 'worker@one.service' is loaded. systemd also
            # knows 'worker@one.service.service', from the template alone: that isn't a service
            # named 'worker@one.service', and doesn't keep the literal from the listed one.
            Reset-ServiceShim -Stdout "worker@one.service loaded active running Worker" `
                -UnitFilesStdout "worker@.service enabled enabled" -PolkitAuthorized

            (Get-Service -Name "worker@one.service").Name | Should -Be "worker@one"

            Stop-Service -Name "worker@one.service" -Exclude "worker@one.service" -ErrorAction Stop
            @((Get-InvocationLog) | Where-Object { $_ -cmatch "^stop --no-ask-password -- worker@one\.service$" }).Count | Should -Be 0
        }

        It "a literal with the unit suffix names the service listed under exactly that name, before the one of the shorter unit" {
            # Both are listed: 'worker@one.service.service', an instance of the template
            # 'worker@.service' that is stopped, and 'worker@one.service', which runs. The
            # first is the service named 'worker@one.service': -Include with that name means
            # that one, and not the other.
            Reset-ServiceShim -Stdout "worker@one.service.service loaded inactive dead Stopped instance`nworker@one.service loaded active running Worker" `
                -UnitFilesStdout "worker@.service enabled enabled" -PolkitAuthorized

            Start-Service -Name * -Include "worker@one.service" -ErrorAction Stop

            $log = Get-InvocationLog
            @($log | Where-Object { $_ -cmatch "^start --no-ask-password -- worker@one\.service\.service$" }).Count | Should -Be 1
            @($log | Where-Object { $_ -cmatch "^start --no-ask-password -- worker@one\.service$" }).Count | Should -Be 0
        }

        It "the manager's output is read without colors, whatever the environment of the caller says" {
            # With SYSTEMD_COLORS=1 in the environment, systemctl colors what it prints, also
            # into a pipe. A state then isn't the word the parser knows.
            $savedColors = $env:SYSTEMD_COLORS
            try {
                $env:SYSTEMD_COLORS = "1"
                Reset-ServiceShim -UnitFilesStdout "masked.service masked enabled`nplain.service enabled enabled"

                $services = Get-Service
                ($services | Where-Object { $_.Name -eq "masked" }).StartType.ToString() | Should -Be "Disabled"
                ($services | Where-Object { $_.Name -eq "plain" }).StartType.ToString() | Should -Be "Automatic"

                # the manager ran with colors turned off
                @((Get-Content "$script:logFile.colors") | Select-Object -Unique) -join "," | Should -Be "SYSTEMD_COLORS=0"
            } finally {
                if ($savedColors) { $env:SYSTEMD_COLORS = $savedColors } else { Remove-Item Env:SYSTEMD_COLORS -ErrorAction SilentlyContinue }
            }
        }

        It "the manager is asked before it's decided whether to stop, as the state may be old" {
            Reset-ServiceShim -Stdout "a.service loaded inactive dead A"
            $saved = Get-Service -Name "a"
            $saved.Status.ToString() | Should -Be "Stopped"

            # The service is started outside of PowerShell in the meantime. A stop through the
            # saved object doesn't go by what it was told before, and stops it.
            Reset-ServiceShim -Stdout "a.service loaded active running A" -PolkitAuthorized
            $saved.Stop()

            @((Get-InvocationLog) | Where-Object { $_ -cmatch "^stop --no-ask-password -- a\.service$" }).Count | Should -Be 1
        }

        It "a wait that times out before it can ask leaves nothing behind for a saved service" {
            Reset-ServiceShim -Stdout "a.service loaded active running A"
            $saved = Get-Service -Name "a"

            # The timeout is over before the manager can be asked. The command that would have
            # been asked for isn't started, and nothing is kept for it: the table of what a
            # pipeline stop goes by doesn't grow with it.
            $flags = [System.Reflection.BindingFlags]"Static,NonPublic"
            $sources = [Microsoft.PowerShell.Commands.UnixServiceController].GetField("s_cancellationSources", $flags).GetValue($null)
            $before = $sources.Count

            $failure = $null
            try {
                $saved.WaitForStatus([System.ServiceProcess.ServiceControllerStatus]::Stopped, [TimeSpan]::Zero)
            } catch {
                $failure = $_.Exception
                while ($failure.InnerException) { $failure = $failure.InnerException }
            }

            $failure.GetType().FullName | Should -Be "System.TimeoutException"
            $sources.Count | Should -Be $before
        }

        It "a literal takes a manager's listing once for a record, whatever the number of services" {
            # Each service of the record is tested against the literal, and for each the
            # unit 'worker@one.service.service' is one the installed template provides. The
            # listing that tells it isn't a service of its own is the costliest answer there
            # is, so it's given once for the record.
            Reset-ServiceShim -Stdout "a.service loaded active running A`nb.service loaded active running B`nc.service loaded active running C" `
                -UnitFilesStdout "worker@.service enabled enabled"

            $services = Get-Service -Exclude "worker@one.service"
            ($services.Name -join ",") | Should -Be "a,b,c"

            # one for the cmdlet's own enumeration, and one for the literal
            $listings = "list-units --type=service --all --plain --no-legend --no-pager"
            @((Get-InvocationLog) | Where-Object { $_ -ceq $listings }).Count | Should -Be 2
        }

        It "a manager that is gone before a service is acted on is reported as one not found" {
            # The service is found while its manager is there. By the time the cmdlet acts
            # on it, the manager's command is gone: that's the failure it is, the one that's
            # reported when no manager is found at all, and not one of the service.
            foreach ($name in "Start-Service", "Stop-Service", "Restart-Service") {
                $commandType = $name.Replace("-", "") + "Command"
                Reset-ServiceShim -Stdout "a.service loaded active running A"
                $saved = Get-Service -Name "a"
                Reset-ServiceShim -Stdout "a.service loaded active running A" -VanishOn "show"

                try {
                    { $saved | & $name -ErrorAction Stop } |
                        Should -Throw -ErrorId "NoServiceManagerFound,Microsoft.PowerShell.Commands.$commandType"
                } finally {
                    # the manager's command is put back for the tests that follow
                    $null = & chmod +x (Join-Path $script:shimDir "systemctl")
                }
            }
        }

        It "a saved controller is asked again before a stop is skipped, whatever it was told before" {
            Reset-ServiceShim -Stdout "a.service loaded inactive dead A"
            $saved = Get-Service -Name "a"
            $saved.Refresh()
            $saved.Status.ToString() | Should -Be "Stopped"

            # The service is started outside of PowerShell in the meantime, so nothing went
            # through a controller. The saved object isn't to go on saying it's stopped when
            # it's asked to stop it.
            Reset-ServiceShim -Stdout "a.service loaded active running A" -PolkitAuthorized
            $saved.Stop()

            @((Get-InvocationLog) | Where-Object { $_ -cmatch "^stop --no-ask-password -- a\.service$" }).Count | Should -Be 1
        }

        It "the timeout of a wait isn't spent on a manager that exited and left its pipes held" {
            # The manager answers the query at once, and leaves a child that holds its
            # output pipes for a while. What's left of the timeout isn't spent on that.
            Reset-ServiceShim -Stdout "a.service loaded active running A" -PipeHolder 3
            $service = Get-Service -Name "a"

            $watch = [System.Diagnostics.Stopwatch]::StartNew()
            $thrown = $null
            try {
                $service.WaitForStatus([System.ServiceProcess.ServiceControllerStatus]::Stopped, [TimeSpan]::FromMilliseconds(300))
            } catch {
                $thrown = $_.Exception
                while ($thrown.InnerException) { $thrown = $thrown.InnerException }
            }
            $watch.Stop()

            # System.TimeoutException is what the shared cmdlet code handles on Unix
            $thrown.GetType().FullName | Should -Be "System.TimeoutException"
            $watch.Elapsed.TotalSeconds | Should -BeLessThan 0.9
        }

        It "Start() and Restart() ask for the service first, and don't act on another one in its place" {
            $units = "bar.service loaded active running Bar`nfoo.service loaded active running Foo"
            Reset-ServiceShim -Stdout $units -ShowTable $units -PolkitAuthorized
            $saved = Get-Service -Name foo

            # 'foo.service' comes to lead to 'bar.service', as an alias does, while the
            # object is saved. The service it was is gone: starting or restarting it isn't to
            # start or restart 'bar', which is what the manager would do with the name.
            Reset-ServiceShim -Stdout "bar.service loaded active running Bar" -ShowTable "bar.service loaded active running Bar`nfoo.service alias bar.service" -PolkitAuthorized

            foreach ($method in "Start", "Restart") {
                $failure = $null
                try {
                    $saved.$method()
                } catch {
                    $failure = $_.Exception
                    while ($failure.InnerException) { $failure = $failure.InnerException }
                }

                # The service is gone, which is what reading its status says.
                $failure | Should -BeOfType [System.InvalidOperationException]
            }

            @((Get-InvocationLog) | Where-Object { $_ -cmatch "^(start|restart) --no-ask-password" }).Count | Should -Be 0
        }

        It "a manager that is gone by the time a command's result is read is reported as one not found" {
            # The command itself succeeds, and then the manager's command disappears: the
            # refresh that -PassThru makes comes up against no manager, as a wait for a stop
            # can. That's reported as the manager not being found, wherever it comes to light.
            $cases = @(
                @{ Cmdlet = "Start-Service"; VanishOn = "start" },
                @{ Cmdlet = "Stop-Service"; VanishOn = "stop" },
                @{ Cmdlet = "Restart-Service"; VanishOn = "restart" }
            )
            foreach ($case in $cases) {
                $commandType = $case.Cmdlet.Replace("-", "") + "Command"
                Reset-ServiceShim -Stdout "a.service loaded active running A" -PolkitAuthorized -VanishOn $case.VanishOn
                try {
                    { & $case.Cmdlet -Name "a" -PassThru -ErrorAction Stop } |
                        Should -Throw -ErrorId "NoServiceManagerFound,Microsoft.PowerShell.Commands.$commandType"
                } finally {
                    # the manager's command is put back for the cases that follow
                    $null = & chmod +x (Join-Path $script:shimDir "systemctl")
                }
            }
        }

        It "a state asked for by an invocation that's over isn't taken as current" {
            Reset-ServiceShim -Stdout "a.service loaded inactive dead A"

            # Get-Service brings the record up to date for its own record, and its object is
            # saved.
            $saved = Get-Service -Name "a" | Get-Service
            $saved.Status.ToString() | Should -Be "Stopped"

            # The service is started outside of PowerShell. The invocation that asked for
            # the state is over, so its answer isn't taken as current any more.
            Reset-ServiceShim -Stdout "a.service loaded active running A" -PolkitAuthorized
            $saved.Stop()

            @((Get-InvocationLog) | Where-Object { $_ -cmatch "^stop --no-ask-password -- a\.service$" }).Count | Should -Be 1
        }

        It "Stop-Service -NoWait has systemd queue the stop, and -PassThru reports it as pending" {
            Reset-ServiceShim -Stdout "a.service loaded active running A" -PolkitAuthorized

            $service = Stop-Service -Name "a" -NoWait -PassThru
            (Get-InvocationLog)[-1] | Should -Be "stop --no-ask-password --no-block -- a.service"
            $service.Status.ToString() | Should -Be "StopPending"

            # Without -NoWait the manager is asked to do the stop before the command returns.
            Reset-ServiceShim -Stdout "a.service loaded active running A" -PolkitAuthorized
            Stop-Service -Name "a"
            (Get-InvocationLog) | Should -Contain "stop --no-ask-password -- a.service"
        }

        It "a controller is refused a name that is null, empty or whitespace, before any manager is asked" {
            $null = Get-Service

            # As on Windows, where ServiceController refuses an empty name.
            foreach ($name in @([NullString]::Value, "", " `t ")) {
                $failure = $null
                try {
                    $null = [Microsoft.PowerShell.Commands.UnixServiceController]::new($name)
                } catch {
                    $failure = $_.Exception
                    while ($failure.InnerException) { $failure = $failure.InnerException }
                }

                $failure | Should -BeOfType [System.ArgumentException]
            }

            # only Get-Service's own listing was asked for
            @((Get-InvocationLog) | Where-Object { $_ -notmatch "^(list-units|list-unit-files) " }).Count | Should -Be 0
        }

        It "Stop-Service -NoWait -PassThru reports a service that is already stopped as stopped" {
            Reset-ServiceShim -Stdout "a.service loaded inactive dead A" -PolkitAuthorized

            $service = Stop-Service -Name "a" -NoWait -PassThru

            # Nothing was queued, so nothing is pending.
            $service.Status.ToString() | Should -Be "Stopped"
            @((Get-InvocationLog) | Where-Object { $_ -cmatch "^stop " }).Count | Should -Be 0
        }

        It "Pause() and Continue() say what they refuse, and about which service" {
            Reset-ServiceShim -Stdout "a.service loaded active running Service A"
            $service = Get-Service -Name "a"

            $failure = $null
            try {
                $service.Pause()
            } catch {
                $failure = $_.Exception
                while ($failure.InnerException) { $failure = $failure.InnerException }
            }

            # The message is one the cmdlets have for this, filled in for the service: no
            # placeholders are left in it.
            $failure | Should -BeOfType [System.PlatformNotSupportedException]
            $failure.Message | Should -Match "cannot be suspended"
            $failure.Message | Should -Match "\(a\)"
            $failure.Message | Should -Not -Match "[{}]"

            $failure = $null
            try {
                $service.Continue()
            } catch {
                $failure = $_.Exception
                while ($failure.InnerException) { $failure = $failure.InnerException }
            }

            # Resuming is refusing to resume, not to suspend.
            $failure.Message | Should -Match "cannot be resumed"
        }

        It "a short wait takes no longer than its own time, pause included" {
            Reset-ServiceShim -Stdout "a.service loaded active running A"
            $service = Get-Service -Name "a"

            # The service runs, and the manager says so well within the 120 ms given: the
            # pause before a second look is no longer than what's left of them.
            $watch = [System.Diagnostics.Stopwatch]::StartNew()
            $failure = $null
            try {
                $service.WaitForStatus([System.ServiceProcess.ServiceControllerStatus]::Stopped, [TimeSpan]::FromMilliseconds(120))
            } catch {
                $failure = $_.Exception
                while ($failure.InnerException) { $failure = $failure.InnerException }
            }
            $watch.Stop()

            $failure.GetType().FullName | Should -Be "System.TimeoutException"
            $watch.Elapsed.TotalMilliseconds | Should -BeLessThan 190
        }

        It "a template's name is that of no service, and isn't asked about" {
            # 'getty@.service' is a template: its instances are the units. Asked about the
            # template itself, systemctl fails instead of reporting a load state.
            Reset-ServiceShim -Stdout "a.service loaded active running A`nb.service loaded active running B" `
                -UnitFilesStdout "getty@.service enabled enabled" -TemplateFails

            $services = Get-Service a, 'getty@', b -ErrorVariable errors -ErrorAction SilentlyContinue

            # a missing service is an error for that name alone, and the others are given
            ($services.Name -join ",") | Should -Be "a,b"
            @($errors).Count | Should -Be 1
            $errors[0].FullyQualifiedErrorId | Should -Be "NoServiceFoundForGivenName,Microsoft.PowerShell.Commands.GetServiceCommand"
            @((Get-InvocationLog) | Where-Object { $_ -match "getty@" }).Count | Should -Be 0
        }

        It "a daemon that goes on running without its unit file is a service all the same" {
            # After its unit file is removed and systemd reloads, a daemon is listed as
            # 'not-found active running'. It can be stopped like any other.
            Reset-ServiceShim -Stdout "ghost.service not-found active running Ghost`nother.service loaded active running Other" -PolkitAuthorized

            $ghost = Get-Service -Name ghost
            $ghost.Status.ToString() | Should -Be "Running"
            $ghost.StartType | Should -Be $null

            Stop-Service -Name * -ErrorAction Stop
            $log = Get-InvocationLog
            @($log | Where-Object { $_ -cmatch "^stop --no-ask-password -- ghost\.service$" }).Count | Should -Be 1
            @($log | Where-Object { $_ -cmatch "^stop --no-ask-password -- other\.service$" }).Count | Should -Be 1

            # A saved object of it says it's running too, once its unit file is gone.
            Reset-ServiceShim -Stdout "ghost.service loaded active running Ghost"
            $saved = Get-Service -Name ghost
            Reset-ServiceShim -Stdout "ghost.service not-found active running Ghost"
            $saved.Refresh()
            $saved.Status.ToString() | Should -Be "Running"
        }

        It "a literal is resolved by the unit queries when every listing fails" {
            # Only systemd is there, so nothing can answer a listing once its listings fail.
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $serviceShim = Join-Path $script:shimDir "service"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $serviceShim "$serviceShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                $units = "ssh.service loaded active running S"
                Reset-ServiceShim -Stdout $units -ShowTable "$units`nsshd.service alias ssh.service"
                $saved = Get-Service -Name "ssh"

                # Every listing fails from here on. Unit queries still answer.
                Reset-ServiceShim -Stdout $units -ShowTable "$units`nsshd.service alias ssh.service" -FailList

                # The alias is asked about, and the service it leads to isn't stopped.
                $saved | Stop-Service -Exclude sshd -ErrorAction Stop
                @((Get-InvocationLog) | Where-Object { $_ -cmatch "^stop --no-ask-password -- ssh\.service$" }).Count | Should -Be 0
            } finally {
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$serviceShim.bak" $serviceShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "Start-Service and Restart-Service don't pass through a transient unit that is gone once it ran" {
            # A transient unit exists for what it does, and systemd collects it when it has
            # finished, which can be before the cmdlet asks for its state again.
            Reset-ServiceShim -UnitFilesStdout "run-1234.service transient enabled`nrun-5678.service transient enabled" `
                -GoneAfter "run-1234.service run-5678.service" -PolkitAuthorized

            $output = @(Start-Service -Name "run-1234" -PassThru -ErrorAction Stop)
            $output.Count | Should -Be 0

            $output = @(Restart-Service -Name "run-5678" -PassThru -ErrorAction Stop)
            $output.Count | Should -Be 0

            # Both did what they were for: they aren't passed on, not left out of it.
            $log = Get-InvocationLog
            @($log | Where-Object { $_ -cmatch "^start --no-ask-password -- run-1234\.service$" }).Count | Should -Be 1
            @($log | Where-Object { $_ -cmatch "^restart --no-ask-password -- run-5678\.service$" }).Count | Should -Be 1
        }

        It "a wait goes by the state assumed after a command once, and asks the manager for every later one" {
            Reset-ServiceShim -Stdout "a.service loaded inactive dead A" -PolkitAuthorized

            $service = Get-Service -Name "a"
            $service.Start()

            # The first wait goes by the state that Start assumed, and doesn't ask the manager.
            $before = (Get-InvocationLog).Count
            $service.WaitForStatus([System.ServiceProcess.ServiceControllerStatus]::Running, [TimeSpan]::FromSeconds(2))
            (Get-InvocationLog).Count | Should -Be $before

            # The service is stopped through another object. A later wait of the first one for
            # 'Running' asks the manager, and so finds that it has to time out.
            (Get-Service -Name "a").Stop()
            $thrown = $null
            try {
                $service.WaitForStatus([System.ServiceProcess.ServiceControllerStatus]::Running, [TimeSpan]::FromMilliseconds(600))
            } catch {
                $thrown = $_.Exception
                while ($thrown.InnerException) { $thrown = $thrown.InnerException }
            }

            $thrown.GetType().FullName | Should -Be "System.TimeoutException"
        }

        It "the timeout of a wait ends a query of the manager that doesn't answer in time" {
            # The manager takes six seconds to answer a query here. The wait is given less
            # than two: the query is ended with it, instead of the wait taking notice of the
            # deadline only once the answer is in.
            Reset-ServiceShim -Stdout "a.service loaded active running A" -QueryHang 6
            $service = Get-Service -Name "a"

            $watch = [System.Diagnostics.Stopwatch]::StartNew()
            $thrown = $null
            try {
                $service.WaitForStatus([System.ServiceProcess.ServiceControllerStatus]::Stopped, [TimeSpan]::FromMilliseconds(800))
            } catch {
                $thrown = $_.Exception
                while ($thrown.InnerException) { $thrown = $thrown.InnerException }
            }
            $watch.Stop()

            # System.TimeoutException is what the shared cmdlet code handles on Unix
            $thrown.GetType().FullName | Should -Be "System.TimeoutException"
            $watch.Elapsed.TotalSeconds | Should -BeLessThan 4
        }

        It "the shim counts its listings without mapfile, as the bash of macOS has none" {
            # The suite is to run on macOS as well, whose /bin/bash is 3.2. Bash reads the file
            # named in BASH_ENV before it runs a script, which takes mapfile out of it here.
            $noMapfile = Join-Path $script:shimDir "no-mapfile.sh"
            Set-Content -Path $noMapfile -Value "enable -n mapfile 2>/dev/null; enable -n readarray 2>/dev/null" -NoNewline
            $savedBashEnv = $env:BASH_ENV
            try {
                $env:BASH_ENV = $noMapfile

                # 'b' isn't there while the first record is handled, and is while the second
                # one is: the later table is used from the second listing on. systemd
                # authorizes the user, so each stop is one command, whoever runs it.
                Reset-ServiceShim -Stdout "a.service loaded active running A" -LaterStdout "a.service loaded inactive dead A`nb.service loaded active running B" -PolkitAuthorized
                'a', 'b' | Stop-Service -Exclude b -ErrorAction Stop

                $log = Get-InvocationLog
                @($log | Where-Object { $_ -cmatch "^stop --no-ask-password -- a\.service$" }).Count | Should -Be 1
                @($log | Where-Object { $_ -cmatch "^stop --no-ask-password -- b\.service$" }).Count | Should -Be 0
            } finally {
                if ($savedBashEnv) { $env:BASH_ENV = $savedBashEnv } else { Remove-Item Env:BASH_ENV -ErrorAction SilentlyContinue }
                Remove-Item $noMapfile -ErrorAction SilentlyContinue
            }
        }

        It "Get-Service supports wildcard patterns in -Name" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon`nsyslog.service loaded inactive dead Syslog"

            $services = Get-Service -Name "ssh*"
            $services.Name | Should -Be "sshd"

            # the '.service'-suffixed pattern also matches
            (Get-Service -Name "sshd.service").Name | Should -Be "sshd"
        }

        It "Get-Service applies the unit suffix to wildcard patterns" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon`nsyslog.service loaded inactive dead Syslog"

            # service names are reported without their unit suffix, so patterns are
            # matched without it as well
            (Get-Service -Name "ssh*.service").Name | Should -Be "sshd"
            @(Get-Service -Name "*.service").Name -join "," | Should -Be "sshd,syslog"
            (Get-Service -Include "ssh*.service").Name | Should -Be "sshd"
            @(Get-Service -Exclude "*.service").Count | Should -Be 0
        }

        It "-Include and -Exclude patterns follow the manager that reported the service" {
            Reset-ServiceShim -UnitFilesStdout "worker@.service enabled enabled" `
                -ShowStdout "LoadState=loaded`nId=worker@one.service`nActiveState=inactive`nSubState=dead`nDescription=Worker"

            # the unit is found without being in the catalog, so there is no catalog to
            # tell whether names carry the unit suffix: the service itself does
            (Get-Service -Name "worker@one" -Include "worker@one.service").Name | Should -Be "worker@one"
            @(Get-Service -Name "worker@one" -Exclude "worker@one.service").Count | Should -Be 0
        }

        It "Get-Service supports -DisplayName with wildcards" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon"

            $services = Get-Service -DisplayName "OpenSSH*"
            $services.Name | Should -Be "sshd"
        }

        It "Get-Service -DisplayName finds installed services that were never loaded" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" `
                -UnitFilesStdout "sshd.service enabled enabled`ncron.service enabled enabled" `
                -DescriptionStdout "Id=sshd.service`nDescription=`n`nId=cron.service`nDescription=Time scheduler"

            # services that are only known from their unit file are listed without a
            # description; it is looked up when a description is read
            (Get-Service -DisplayName "Time*").Name | Should -Be "cron"
        }

        It "a service that was never loaded has the same description however it is found" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" `
                -UnitFilesStdout "sshd.service enabled enabled`ncron.service enabled enabled`nrsyslog.service enabled enabled" `
                -DescriptionStdout "Id=sshd.service`nDescription=`n`nId=cron.service`nDescription=Time scheduler`n`nId=rsyslog.service`nDescription=System logger"

            $byName = Get-Service -Name "cron"
            $byName.DisplayName | Should -Be "Time scheduler"
            $byName.Description | Should -Be "Time scheduler"
            (Get-Service -DisplayName "Time*").Name | Should -Be "cron"

            # Each cmdlet takes its own enumeration, and looks the missing descriptions up
            # once for that enumeration: four invocations, four lookups. Each lookup is
            # one batch for both services that lack a description, not one per service.
            Get-Service | Select-Object -Property DisplayName | Out-Null
            (Get-Service | Where-Object { $_.Name -eq "rsyslog" }).DisplayName | Should -Be "System logger"
            $log = Get-InvocationLog
            $lookups = @($log | Where-Object { $_ -match "^show --property=Id,Description" })
            $lookups.Count | Should -Be 4
            @($log | Where-Object { $_ -match "^show --property=Id,Description --no-pager -- cron\.service rsyslog\.service$" }).Count | Should -Be 4
        }

        It "Get-Service supports -Include and -Exclude" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon`ncron.service loaded inactive dead Cron"

            (Get-Service -Include "ssh*").Name | Should -Be "sshd"
            (Get-Service -Exclude "ssh*").Name | Should -Be "cron"
        }

        It "Get-Service writes a non-terminating error for a missing service" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon"

            { Get-Service -Name "nosuchservice" -ErrorAction Stop } |
                Should -Throw -ErrorId "NoServiceFoundForGivenName,Microsoft.PowerShell.Commands.GetServiceCommand"
        }

        It "a name is never taken for an option of the manager" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon"

            # the name follows '--', so that systemctl can't read it as '--machine',
            # which would have it talk to another machine
            { Get-Service -Name "--machine=user@host" -ErrorAction Stop } |
                Should -Throw -ErrorId "NoServiceFoundForGivenName,Microsoft.PowerShell.Commands.GetServiceCommand"
            (Get-InvocationLog)[-1] | Should -Be "show --property=LoadState,Id,ActiveState,SubState,Description,UnitFileState --no-pager -- --machine=user@host.service"
        }

        It "a unit query that the manager doesn't answer isn't taken for a missing unit" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" `
                -Stderr "Failed to connect to bus: No such file or directory" -ExitCode 1 -ShowFails

            # 'sshd' exists, but whether 'SSHD' does is what the manager didn't say. That is
            # what's reported: the lookup must not go on to the differently cased service.
            { Get-Service -Name "SSHD" -ErrorAction Stop } |
                Should -Throw -ErrorId "System.ComponentModel.Win32Exception,Microsoft.PowerShell.Commands.GetServiceCommand"
            { Stop-Service -Name "SSHD" -ErrorAction Stop } |
                Should -Throw -ErrorId "System.ComponentModel.Win32Exception,Microsoft.PowerShell.Commands.StopServiceCommand"
            @((Get-InvocationLog) | Where-Object { $_ -match "^(stop --no-ask-password|-n )" }).Count | Should -Be 0
        }

        It "a saved service stays with its manager when that manager fails" {
            Reset-ServiceShim -Stdout "cron.service loaded active running Cron"
            $saved = Get-Service -Name "cron"

            # systemd stops answering. The sysvinit wrapper still does, and many systems
            # have an init script of the same name.
            Reset-ServiceShim -Stderr "[ + ]  cron" -FailManager "systemctl launchctl"

            # the failure of systemd is what's reported: nothing is stopped through sysvinit
            { $saved | Stop-Service -ErrorAction Stop } |
                Should -Throw -ErrorId "System.ComponentModel.Win32Exception,Microsoft.PowerShell.Commands.StopServiceCommand"
            @((Get-InvocationLog) | Where-Object { $_ -match "cron stop" }).Count | Should -Be 0
        }

        It "a saved service isn't turned into the unit its name now is an alias of" {
            Reset-ServiceShim -Stdout "foo.service loaded active running Foo"
            $saved = Get-Service -Name "foo"

            # 'foo.service' is gone, and its name now leads to the distinct 'bar.service'
            Reset-ServiceShim -ShowStdout "LoadState=loaded`nId=bar.service`nActiveState=active`nSubState=running`nDescription=Bar`nUnitFileState=enabled"

            # The service is reported as gone, and 'bar' isn't stopped or started in its place.
            $output = @($saved | Stop-Service -PassThru -ErrorVariable stopErrors -ErrorAction SilentlyContinue)
            $output.Count | Should -Be 0
            @($stopErrors).Count | Should -Be 1
            $stopErrors[0].FullyQualifiedErrorId | Should -Be "CouldNotStopService,Microsoft.PowerShell.Commands.StopServiceCommand"
            { $saved | Start-Service -ErrorAction Stop } |
                Should -Throw -ErrorId "CouldNotStartService,Microsoft.PowerShell.Commands.StartServiceCommand"
            @((Get-InvocationLog) | Where-Object { $_ -match "^(start|restart|stop) --no-ask-password|^-n " }).Count | Should -Be 0
        }

        It "a saved service that is gone doesn't need a listing to say so" {
            Reset-ServiceShim -Stdout "a.service loaded active running A`nb.service loaded active running B"
            $saved = Get-Service -Name "a", "b"

            # 'a' is gone, and the listings fail from here on, while unit queries still answer.
            Reset-ServiceShim -Stdout "b.service loaded active running B" -FailList
            $output = @($saved | Stop-Service -PassThru -ErrorVariable stopErrors -ErrorAction SilentlyContinue)

            # The query said that 'a' is gone. That's one service's failure: the service after it is still stopped.
            @($stopErrors).Count | Should -Be 1
            $stopErrors[0].FullyQualifiedErrorId | Should -Be "CouldNotStopService,Microsoft.PowerShell.Commands.StopServiceCommand"
            $output.Count | Should -Be 1
            @((Get-InvocationLog) | Where-Object { $_ -match "stop --no-ask-password -- b\.service$" }).Count | Should -BeGreaterThan 0
        }

        It "a dependency lookup stays with the manager of the service" {
            # 'parent' isn't listed, so the service comes from its unit query alone and has
            # no enumeration of its own to resolve dependencies against.
            Reset-ServiceShim -ShowStdout "LoadState=loaded`nId=parent.service`nActiveState=active`nSubState=running`nDescription=Parent`nUnitFileState=enabled"
            $saved = Get-Service -Name "parent"

            # systemd's listings fail while its unit query still answers, and the sysvinit
            # wrapper knows an init script of the dependency's name.
            Reset-ServiceShim -ShowStdout "LoadState=loaded`nId=parent.service`nActiveState=active`nSubState=running`nDescription=Parent`nUnitFileState=enabled" `
                -Stderr "[ + ]  cron" -DependencyStdout "cron.service" -FailList -FailManager "launchctl" -ExitCode 1

            # The failure of systemd is what's reported: the sysvinit 'cron' is no dependency.
            { $saved | Get-Service -RequiredServices -ErrorAction Stop } |
                Should -Throw -ErrorId "System.ComponentModel.Win32Exception,Microsoft.PowerShell.Commands.GetServiceCommand"
            @((Get-InvocationLog) | Where-Object { $_ -eq "--status-all" }).Count | Should -Be 0
        }

        It "Restart-Service reports a service that is gone, and goes on with the next" {
            Reset-ServiceShim -Stdout "a.service loaded active running A`nb.service loaded active running B"
            $saved = Get-Service -Name "a", "b"

            # 'a' is gone by now
            Reset-ServiceShim -Stdout "b.service loaded active running B"
            $errors = $null
            @($saved) | Restart-Service -ErrorVariable errors -ErrorAction SilentlyContinue

            # That's one service's failure, and the service after it is still restarted.
            @($errors).Count | Should -Be 1
            $errors[0].FullyQualifiedErrorId | Should -Be "CouldNotRestartService,Microsoft.PowerShell.Commands.RestartServiceCommand"
            @((Get-InvocationLog) | Where-Object { $_ -match "restart --no-ask-password -- b\.service$" }).Count | Should -BeGreaterThan 0
        }

        It "a dependency lookup of a refreshed record doesn't enumerate again" {
            Reset-ServiceShim -Stdout "a.service loaded active running A`nb.service loaded active running B`nnetwork.service loaded active running Network" `
                -DependencyStdout "network.service"

            # Each record is refreshed, by a query for its unit alone. The dependencies are
            # still resolved against the one enumeration.
            $services = Get-Service -Name "a", "b"
            $required = @($services | Get-Service -RequiredServices)
            $required.Count | Should -Be 2
            @((Get-InvocationLog) | Where-Object { $_ -match "^list-units " }).Count | Should -Be 1
        }

        It "a dependency is reported as it is now, not as the enumeration had it" {
            Reset-ServiceShim -Stdout "parent.service loaded active running Parent`ndep.service loaded inactive dead Dep" `
                -DependencyStdout "dep.service"
            $saved = Get-Service -Name "parent"

            # The dependency is started after the parent was got.
            Start-Service -Name "dep"
            $required = @($saved | Get-Service -RequiredServices)
            $required[0].Name | Should -Be "dep"
            $required[0].Status.ToString() | Should -Be "Running"
        }

        It "a dependency that is gone since isn't reported" {
            Reset-ServiceShim -Stdout "parent.service loaded active running Parent`ndep.service loaded active running Dep" `
                -DependencyStdout "dep.service"
            $saved = Get-Service -Name "parent"

            Reset-ServiceShim -Stdout "parent.service loaded active running Parent" -DependencyStdout "dep.service"
            $required = @(Get-Service -InputObject $saved -RequiredServices)
            $required.Count | Should -Be 0
        }

        It "what a failed command wrote to both streams is reported, both" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" `
                -Stderr "sudo: unable to resolve host myhost: Name or service not known" `
                -OperationStdout "Stopping sshd (via systemctl): [FAILED]" -ExitCode 1

            $failure = $null
            try {
                Stop-Service -Name "sshd" -ErrorAction Stop
            } catch {
                $failure = $_
            }

            # A warning of sudo on standard error doesn't hide what the script said on
            # standard output.
            $failure.Exception.Message | Should -Match "unable to resolve host"
            $failure.Exception.Message | Should -Match "\[FAILED\]"
        }

        It "a failed query reports what it wrote to standard output too" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" `
                -DependencyStdout "Failed to connect to bus: No such file or directory" -QueryFails -ExitCode 1

            $failure = $null
            try {
                $null = Get-Service -Name "sshd" -RequiredServices -ErrorAction Stop
            } catch {
                $failure = $_
            }

            $failure.FullyQualifiedErrorId | Should -Be "System.ComponentModel.Win32Exception,Microsoft.PowerShell.Commands.GetServiceCommand"
            $failure.Exception.Message | Should -Match "Failed to connect to bus"
        }

        It "Stop-Service calls 'systemctl stop <unit>'" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon"

            Stop-Service -Name "sshd"

            $log = Get-InvocationLog
            $expected = "stop --no-ask-password -- sshd.service"
            $log[-1] | Should -Be $expected
            if ($script:isRoot) {
                # root is authorized by itself
                @($log | Where-Object { $_ -match "^-n " }).Count | Should -Be 0
            } else {
                # a user who isn't root is denied first; the command is then repeated
                # through 'sudo -n', which never prompts for a password
                # by its name, so that sudo looks it up as its configuration says
                $log[-2] | Should -Be "-n systemctl $expected"
                $log[-3] | Should -Be $expected
            }
        }

        It "Stop-Service does not invoke the manager for a service that is not running" {
            Reset-ServiceShim -Stdout "cron.service loaded inactive dead Cron"

            Stop-Service -Name "cron"

            $log = Get-InvocationLog
            @($log | Where-Object { $_ -match "stop --no-ask-password -- cron\.service$" }).Count | Should -Be 0
        }

        It "Start-Service calls 'systemctl start <unit>' and supports -PassThru" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon"

            $service = Start-Service -Name "sshd" -PassThru
            $service.Name | Should -Be "sshd"
            $service.Status.ToString() | Should -Be "Running"

            # the object written for -PassThru reflects a query of the manager. Root runs
            # the command once; another user runs it first without elevation.
            $log = Get-InvocationLog
            @($log | Where-Object { $_ -match "^start --no-ask-password -- sshd\.service$" }).Count |
                Should -Be $(if ($script:isRoot) { 1 } else { 2 })
            $log[-1] | Should -Be "show --property=LoadState,Id,ActiveState,SubState,Description,UnitFileState --no-pager -- sshd.service"
        }

        It "Start-Service -PassThru reports the state the manager reports" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" `
                -ShowStdout "LoadState=loaded`nId=sshd.service`nActiveState=inactive`nSubState=dead`nDescription=OpenSSH server daemon`nUnitFileState=enabled"

            # a oneshot unit can complete successfully and be inactive again by the time
            # the command returns; the output object must not claim that it is running
            (Start-Service -Name "sshd" -PassThru).Status.ToString() | Should -Be "Stopped"
        }

        It "Restart-Service calls the manager's native restart operation" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon"

            Restart-Service -Name "sshd"

            # A native restart preserves the manager's dependency semantics, for example
            # services stopped through PartOf= are restarted as well.
            $log = Get-InvocationLog
            $log | Should -Contain "restart --no-ask-password -- sshd.service"
            @($log | Where-Object { $_ -match "^(stop|start) --no-ask-password" }).Count | Should -Be 0
        }

        It "Restart-Service supports -PassThru and reports manager failures" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon"

            $service = Restart-Service -Name "sshd" -PassThru
            $service.Name | Should -Be "sshd"
            $service.Status.ToString() | Should -Be "Running"

            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" -Stderr "Failed to restart sshd.service" -ExitCode 1
            { Restart-Service -Name "sshd" -ErrorAction Stop } |
                Should -Throw -ErrorId "CouldNotRestartService,Microsoft.PowerShell.Commands.RestartServiceCommand"
        }

        It "Stop-Service -NoWait stops without waiting" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon"

            Stop-Service -Name "sshd" -NoWait

            # 'systemctl stop' waits for the stop job by default: without waiting, systemd is
            # asked to queue it and report back at once
            (Get-InvocationLog)[-1] | Should -Be "stop --no-ask-password --no-block -- sshd.service"
        }

        It "Stop-Service supports the pipeline and -WhatIf does not stop the service" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon"

            Get-Service -Name "sshd" | Stop-Service
            (Get-InvocationLog)[-1] | Should -Match "^stop --no-ask-password -- sshd\.service$"

            # the shim reports a service as stopped once a stop command was issued for it,
            # so start over from a running service: stopping it would otherwise be a no-op
            # whether or not -WhatIf was honored
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon"
            (Get-Service -Name "sshd").Status.ToString() | Should -Be "Running"

            Get-Service -Name "sshd" | Stop-Service -WhatIf

            # -WhatIf must not run the stop command, neither directly nor through sudo
            $log = Get-InvocationLog
            @($log | Where-Object { $_ -match "stop --no-ask-password" }).Count | Should -Be 0
        }

        It "Stop-Service -PassThru reports the state the manager reports" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon"

            $service = Stop-Service -Name "sshd" -PassThru

            # The whole state is the manager's, not only the status that the stop assumed.
            $service.Status.ToString() | Should -Be "Stopped"
            $service.SubState | Should -Be "dead"
        }

        It "a pipeline over many services refreshes each one with a single-unit query" {
            Reset-ServiceShim -Stdout "a.service loaded active running A`nb.service loaded active running B`nc.service loaded inactive dead C"

            # every piped service is brought up to date when its record is processed, but
            # with one small query per service: the catalog isn't enumerated again
            Get-Service | Stop-Service -WhatIf
            $log = Get-InvocationLog
            @($log | Where-Object { $_ -match "^list-units " }).Count | Should -Be 1
            @($log | Where-Object { $_ -match "^show --property=LoadState" }).Count | Should -Be 3
        }

        It "a later pipeline record sees the state an earlier cmdlet produced" {
            Reset-ServiceShim -Stdout "a.service loaded inactive dead A`nb.service loaded inactive dead B"

            # both are stopped at first. By the time Stop-Service handles 'b', Start-Service
            # has started it: it must not go by the catalog it saw at 'a' and skip stopping it
            Get-Service a, b | Start-Service -PassThru | Stop-Service
            $log = Get-InvocationLog
            $log | Should -Contain "stop --no-ask-password -- a.service"
            $log | Should -Contain "stop --no-ask-password -- b.service"
        }

        It "names that arrive one record at a time get the state of their own record" {
            Reset-ServiceShim -Stdout "a.service loaded inactive dead A`nb.service loaded inactive dead B"

            # Both are stopped at first. By the time Stop-Service handles 'b', the upstream
            # command has started it: the enumeration it took for 'a' still says 'stopped'.
            'a', 'b' | ForEach-Object { Start-Service $_; $_ } | Stop-Service

            $log = Get-InvocationLog
            @($log | Where-Object { $_ -match "stop --no-ask-password -- a\.service$" }).Count | Should -BeGreaterThan 0
            @($log | Where-Object { $_ -match "stop --no-ask-password -- b\.service$" }).Count | Should -BeGreaterThan 0
        }

        It "a piped service is never replaced by a differently cased one" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon"
            $saved = Get-Service -Name "sshd"

            # 'sshd' is gone, and only the distinct 'SSHD' is left
            Reset-ServiceShim -Stdout "SSHD.service loaded active running Upper"
            $saved | Stop-Service -ErrorVariable stopErrors -ErrorAction SilentlyContinue

            # stopping it fails, and nothing is stopped in its place
            @($stopErrors).Count | Should -Be 1
            $stopErrors[0].FullyQualifiedErrorId | Should -Be "CouldNotStopService,Microsoft.PowerShell.Commands.StopServiceCommand"
            $log = Get-InvocationLog
            @($log | Where-Object { $_ -match "^(stop|kill|restart) " }).Count | Should -Be 0
        }

        It "Get-Service -InputObject observes the current state of a saved service object" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon"
            $saved = Get-Service -Name "sshd"
            $saved.Status.ToString() | Should -Be "Running"

            # the service is stopped outside of PowerShell
            Reset-ServiceShim -Stdout "sshd.service loaded inactive dead OpenSSH server daemon"
            (Get-Service -InputObject $saved).Status.ToString() | Should -Be "Stopped"
        }

        It "a refresh that doesn't reach the manager doesn't report the service as gone" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon"
            $saved = Get-Service -Name "sshd"
            $saved.Status.ToString() | Should -Be "Running"

            # the manager stops answering
            Reset-ServiceShim -Stderr "System has not been booted with systemd" -ExitCode 1
            $env:PS_SERVICE_SHIM_ENUM_FAILS = "1"
            $failure = $null
            try {
                $saved.Refresh()
            } catch {
                # A method's exception arrives wrapped, the way it does for WaitForStatus
                $failure = $_.Exception
                while ($failure.InnerException) { $failure = $failure.InnerException }
            }

            $failure | Should -BeOfType [System.ComponentModel.Win32Exception]

            # While the manager doesn't answer, a read has no status to give: PowerShell
            # reports nothing for a property whose getter throws, and yields nothing. The
            # read must not take the service for gone, nor go by the saved state, but ask
            # the manager again.
            $before = (Get-InvocationLog).Count
            $saved.Status | Should -Be $null
            (Get-InvocationLog).Count | Should -BeGreaterThan $before

            # once the manager answers again, its answer is read
            Reset-ServiceShim -Stdout "sshd.service loaded inactive dead OpenSSH server daemon"
            $saved.Status.ToString() | Should -Be "Stopped"
        }

        It "a command that reports its failure on standard output is reported with it" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" `
                -OperationStdout "Stopping sshd (via systemctl): [FAILED]" -ExitCode 1

            $failure = $null
            try {
                Stop-Service -Name "sshd" -ErrorAction Stop
            } catch {
                $failure = $_
            }

            # init scripts often write what went wrong to standard output only
            $failure.FullyQualifiedErrorId | Should -Be "CouldNotStopService,Microsoft.PowerShell.Commands.StopServiceCommand"
            $failure.Exception.Message | Should -Match "\[FAILED\]"
        }

        It "reports a non-terminating error with stderr when the command fails" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" -Stderr "Failed to stop sshd.service" -ExitCode 1

            { Stop-Service -Name "sshd" -ErrorAction Stop } |
                Should -Throw -ErrorId "CouldNotStopService,Microsoft.PowerShell.Commands.StopServiceCommand"
        }

        It "reports a manager failure mentioning a password as a manager failure" {
            if (Test-SkipAsRoot -Because "sudo is not used when running as root") { return }

            # a diagnostic of sudo only counts as a failure to elevate when it says so
            Reset-ServiceShim -Stdout "password-store.service loaded active running Password store" -Stderr "Failed to stop password-store.service" -ExitCode 1

            { Stop-Service -Name "password-store" -ErrorAction Stop } |
                Should -Throw -ErrorId "CouldNotStopService,Microsoft.PowerShell.Commands.StopServiceCommand"
        }

        It "keeps the manager's error when sudo only prints a warning" {
            if (Test-SkipAsRoot -Because "sudo is not used when running as root") { return }

            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" `
                -Stderr "sudo: unable to resolve host myhost: Name or service not known`nFailed to stop sshd.service" -ExitCode 1

            # the warning doesn't keep sudo from running the command, so the failure of
            # the command is the one reported
            { Stop-Service -Name "sshd" -ErrorAction Stop } |
                Should -Throw -ErrorId "CouldNotStopService,Microsoft.PowerShell.Commands.StopServiceCommand"
        }

        It "throws a terminating error when the service manager enumeration fails" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" -Stderr "System has not been booted with systemd" -ExitCode 1
            $env:PS_SERVICE_SHIM_ENUM_FAILS = "1"

            { Stop-Service -Name "sshd" -ErrorAction Stop } |
                Should -Throw -ErrorId "System.ComponentModel.Win32Exception,Microsoft.PowerShell.Commands.StopServiceCommand"
        }

        It "runs the manager without sudo when systemd already authorizes the user" {
            if (Test-SkipAsRoot -Because "sudo is not used when running as root") { return }

            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" -PolkitAuthorized

            Stop-Service -Name "sshd"

            # a polkit rule can allow the operation without elevation
            $log = Get-InvocationLog
            @($log | Where-Object { $_ -match "^-n " }).Count | Should -Be 0
            @($log | Where-Object { $_ -match "^stop --no-ask-password -- sshd\.service$" }).Count | Should -Be 1
        }

        It "a command systemd let the user run isn't run again as root when it fails" {
            if (Test-SkipAsRoot -Because "elevation isn't involved when running as root") { return }

            # systemd authorized the user, and the job itself failed. That is the failure
            # to report, and the job must not be started a second time, as root.
            Reset-ServiceShim -Stdout "sshd.service loaded inactive dead OpenSSH server daemon" -PolkitAuthorized `
                -Stderr "Job for sshd.service failed because the control process exited with error code.`nFailed to start sshd.service: Unit sshd.service has a bad unit file setting." -ExitCode 1

            $failure = $null
            try {
                Start-Service -Name "sshd" -ErrorAction Stop
            } catch {
                $failure = $_
            }

            $failure.FullyQualifiedErrorId | Should -Be "CouldNotStartService,Microsoft.PowerShell.Commands.StartServiceCommand"
            $failure.Exception.Message | Should -Match "bad unit file setting"
            $log = Get-InvocationLog
            $log[-1] | Should -Be "start --no-ask-password -- sshd.service"
            @($log | Where-Object { $_ -match "start --no-ask-password" }).Count | Should -Be 1
        }

        It "the failure of a command systemd let the user run isn't replaced by SudoRequired" {
            if (Test-SkipAsRoot -Because "elevation isn't involved when running as root") { return }

            $sudoPath = Join-Path $script:shimDir "sudo"
            Move-Item $sudoPath "$sudoPath.bak"
            $savedPath = $env:PATH
            $env:PATH = $script:shimDir
            try {
                # without sudo, a user who was allowed to run the command is told why the
                # command failed, not that they need elevation
                Reset-ServiceShim -Stdout "sshd.service loaded inactive dead OpenSSH server daemon" -PolkitAuthorized `
                    -Stderr "Failed to start sshd.service: Unit sshd.service is masked." -ExitCode 1

                { Start-Service -Name "sshd" -ErrorAction Stop } |
                    Should -Throw -ErrorId "CouldNotStartService,Microsoft.PowerShell.Commands.StartServiceCommand"
            } finally {
                Move-Item "$sudoPath.bak" $sudoPath
                $env:PATH = $savedPath
            }
        }

        It "a failure that mentions a denial further on isn't one" {
            if (Test-SkipAsRoot -Because "elevation isn't involved when running as root") { return }

            # the program of the unit can't be executed: that is a failure of the unit
            Reset-ServiceShim -Stdout "sshd.service loaded inactive dead OpenSSH server daemon" -PolkitAuthorized `
                -Stderr "sshd.service: Failed at step EXEC spawning /usr/sbin/sshd: Permission denied`nFailed to start sshd.service: Unit sshd.service has a bad unit file setting." -ExitCode 1

            { Start-Service -Name "sshd" -ErrorAction Stop } |
                Should -Throw -ErrorId "CouldNotStartService,Microsoft.PowerShell.Commands.StartServiceCommand"

            # the job was started once, by the user, and not again through sudo
            $log = Get-InvocationLog
            @($log | Where-Object { $_ -eq "start --no-ask-password -- sshd.service" }).Count | Should -Be 1
            @($log | Where-Object { $_ -match "^-n " }).Count | Should -Be 0
        }

        It "each way systemctl has of refusing a command leads to sudo" {
            if (Test-SkipAsRoot -Because "elevation isn't involved when running as root") { return }

            # What follows 'Failed to stop sshd.service: ' depends on the version of
            # systemd and on whether polkit asked for authentication, refused, or isn't
            # installed at all.
            $reasons = @(
                "Access denied as the requested operation requires interactive authentication. However, interactive authentication has not been enabled by the calling program.",
                "Access denied",
                "Permission denied",
                "Interactive authentication required."
            )
            foreach ($reason in $reasons) {
                Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" -Denial $reason

                Stop-Service -Name "sshd" -ErrorAction Stop

                # the command was tried once by the user and once more through sudo; the
                # reason is part of both sides, so that a failure names which one it was
                $log = Get-InvocationLog
                $attempts = @($log | Where-Object { $_ -eq "stop --no-ask-password -- sshd.service" }).Count
                $elevated = @($log | Where-Object { $_ -match "^-n " }).Count
                "$reason => attempts=$attempts elevated=$elevated" | Should -Be "$reason => attempts=2 elevated=1"
            }
        }

        It "a command whose failure decides about sudo runs with an English locale" {
            if (Test-SkipAsRoot -Because "elevation isn't involved when running as root") { return }

            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon"

            Stop-Service -Name "sshd"

            # systemctl reports in the locale of its environment. Its wording is read to
            # tell a refusal to the user from a failure of the unit, so it must be fixed:
            # for the attempt of the user and for the one through sudo.
            (Get-Content "$script:logFile.locale") -join "," | Should -Be "C,C"
        }

        It "the command of root keeps the locale of the user" {
            # The root flag is established in BeforeAll, after the tests were already
            # created, so 'It -Skip' can't use it; the test requests the skip when it runs.
            if (-not $script:isRoot) {
                Set-ItResult -Skipped -Because "only root runs the command without elevation"
                return
            }

            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" -Denial "Permission denied"

            Stop-Service -Name "sshd"

            # Nothing is read from what root's command reported: a refusal to the user
            # can't be what made it fail, so its messages are left in the user's language.
            $expected = if ($env:LC_MESSAGES) { $env:LC_MESSAGES } else { "unset" }
            (Get-Content "$script:logFile.locale") -join "," | Should -Be $expected
        }

        It "reports a clear error when sudo requires a password" {
            if (Test-SkipAsRoot -Because "sudo is not used when running as root") { return }

            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" -Stderr "sudo: a password is required" -ExitCode 1

            { Stop-Service -Name "sshd" -ErrorAction Stop } |
                Should -Throw -ErrorId "SudoRequired,Microsoft.PowerShell.Commands.StopServiceCommand"
        }

        It "reports a clear error when sudo doesn't allow the user to run the command" {
            if (Test-SkipAsRoot -Because "sudo is not used when running as root") { return }

            # The sudoers plugin prints its policy denials without the 'sudo:' that the
            # other diagnostics of sudo carry.
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" `
                -Stderr "Sorry, user tester is not allowed to execute '$script:shimDir/systemctl stop --no-ask-password -- sshd.service' as root on myhost." -ExitCode 1

            { Stop-Service -Name "sshd" -ErrorAction Stop } |
                Should -Throw -ErrorId "SudoRequired,Microsoft.PowerShell.Commands.StopServiceCommand"
        }

        It "reports a clear error for each denial that sudo prints without its prefix" {
            if (Test-SkipAsRoot -Because "sudo is not used when running as root") { return }

            $command = "'$script:shimDir/systemctl stop --no-ask-password -- sshd.service'"
            $denials = @(
                "Sorry, user tester is not allowed to execute $command as root:wheel on myhost.",
                "Sorry, user tester may not run sudo on myhost.",
                "tester is not in the sudoers file.",
                "tester is not in the sudoers file.  This incident will be reported.",
                "tester is not allowed to run sudo on myhost."
            )
            foreach ($denial in $denials) {
                Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" -Stderr $denial -ExitCode 1

                $errorId = $null
                try {
                    Stop-Service -Name "sshd" -ErrorAction Stop
                } catch {
                    $errorId = $_.FullyQualifiedErrorId
                }

                # the denial is part of both sides, so that a failure names the one it was
                "$denial => $errorId" | Should -Be "$denial => SudoRequired,Microsoft.PowerShell.Commands.StopServiceCommand"
            }
        }

        It "the wording of sudo-rs is recognized too" {
            if (Test-SkipAsRoot -Because "sudo is not used when running as root") { return }

            # sudo-rs is the Rust implementation of sudo that some distributions ship as
            # sudo. It has its own wording, with the prefix like every diagnostic of sudo.
            $command = "'$script:shimDir/systemctl stop --no-ask-password -- sshd.service'"
            $refusals = @(
                "sudo: Sorry, user tester is not allowed to execute $command as root on myhost.",
                "sudo: Sorry, user tester may not run $command on myhost.",
                "sudo: interactive authentication is required",
                "sudo: I'm sorry tester. I'm afraid I can't do that",
                "sudo: maximum 3 incorrect authentication attempts",
                "sudo: user 'tester' not found"
            )
            foreach ($refusal in $refusals) {
                Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" -Stderr $refusal -ExitCode 1

                $errorId = $null
                try {
                    Stop-Service -Name "sshd" -ErrorAction Stop
                } catch {
                    $errorId = $_.FullyQualifiedErrorId
                }

                # the refusal is part of both sides, so that a failure names which one it was
                "$refusal => $errorId" | Should -Be "$refusal => SudoRequired,Microsoft.PowerShell.Commands.StopServiceCommand"
            }
        }

        It "a command that sudo can't find isn't a refusal to elevate" {
            if (Test-SkipAsRoot -Because "sudo is not used when running as root") { return }

            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" `
                -Stderr "sudo: '$script:shimDir/systemctl': command not found" -ExitCode 1

            # the command is what's missing there, not the authorization
            { Stop-Service -Name "sshd" -ErrorAction Stop } |
                Should -Throw -ErrorId "CouldNotStopService,Microsoft.PowerShell.Commands.StopServiceCommand"
        }

        It "a user that a script doesn't find isn't a refusal of sudo" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" `
                -Stderr "user 'postgres' not found" -ExitCode 1

            # The words are sudo-rs's only with its prefix. Without it, they're the command's.
            { Stop-Service -Name "sshd" -ErrorAction Stop } |
                Should -Throw -ErrorId "CouldNotStopService,Microsoft.PowerShell.Commands.StopServiceCommand"
        }

        It "a failure of the command that only resembles a denial is reported as the command's" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" `
                -Stderr "Sorry, the user is not allowed to execute this operation.`nuser tester is not in the sudoers list." -ExitCode 1

            # the output of the command shares the stream with the messages of sudo, so a
            # denial is recognized by its whole format, not by words it contains
            { Stop-Service -Name "sshd" -ErrorAction Stop } |
                Should -Throw -ErrorId "CouldNotStopService,Microsoft.PowerShell.Commands.StopServiceCommand"
        }

        It "starts sudo with an English locale so that its diagnostics are recognized" {
            if (Test-SkipAsRoot -Because "sudo is not used when running as root") { return }

            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon"

            # Whether elevation failed is told by the wording of sudo's own messages, so
            # those are English whatever the user's locale. The rest of the locale is the
            # user's: an init script hands its environment on to the daemon it starts,
            # whose encoding and collation are to stay what the user's are.
            $savedLocale = @{ LANG = $env:LANG; LANGUAGE = $env:LANGUAGE; LC_ALL = $env:LC_ALL }
            $env:LANG = "C.UTF-8"
            $env:LANGUAGE = "de"
            $env:LC_ALL = "C.UTF-8"
            try {
                Stop-Service -Name "sshd"
                (Get-Content "$script:logFile.sudo") -join "," | Should -Be "LC_MESSAGES=C,LANGUAGE=unset,LC_ALL=unset,LANG=C.UTF-8"
            } finally {
                foreach ($name in "LANG", "LANGUAGE", "LC_ALL") {
                    Set-Item "Env:$name" $savedLocale[$name] -ErrorAction SilentlyContinue
                    if (-not $savedLocale[$name]) { Remove-Item "Env:$name" -ErrorAction SilentlyContinue }
                }
            }
        }

        It "the categories LC_ALL stands in for keep their locale, and only messages are fixed" {
            # Only the command of a user has its refusal read, so only that one runs with a
            # fixed locale: root's command keeps the locale of the user.
            if (Test-SkipAsRoot -Because "only a user's command runs with a fixed locale") { return }

            # systemd authorizes the user, so the command runs without elevation.
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" -PolkitAuthorized

            # LC_ALL stands in for every category at once. Leaving it off would make them all
            # go by LANG or by each LC_* of its own, so each one gets from LC_ALL what it
            # stood in for. Only messages are fixed, as their wording is read: the encoding
            # and the collation an init script hands on to the daemon it starts stay the user's.
            $saved = @{}
            foreach ($name in "LANG", "LC_ALL", "LC_CTYPE", "LC_COLLATE") {
                $saved[$name] = [Environment]::GetEnvironmentVariable($name)
            }

            try {
                $env:LANG = "C"
                $env:LC_ALL = "C.UTF-8"
                Remove-Item Env:LC_CTYPE, Env:LC_COLLATE -ErrorAction SilentlyContinue
                Stop-Service -Name "sshd"
                (Get-Content "$script:logFile.locale") -join "," | Should -Be "C"
                (Get-Content "$script:logFile.nonmsg") -join "," | Should -Be "LC_CTYPE=C.UTF-8,LC_COLLATE=C.UTF-8"

                # Without LC_ALL a category the user set stays as it is, and one that LANG
                # stands in for is left to it.
                Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" -PolkitAuthorized
                Remove-Item Env:LC_ALL -ErrorAction SilentlyContinue
                $env:LANG = "C.UTF-8"
                $env:LC_COLLATE = "C"
                Stop-Service -Name "sshd"
                (Get-Content "$script:logFile.nonmsg") -join "," | Should -Be "LC_CTYPE=unset,LC_COLLATE=C"
            } finally {
                foreach ($name in "LANG", "LC_ALL", "LC_CTYPE", "LC_COLLATE") {
                    [Environment]::SetEnvironmentVariable($name, $saved[$name])
                }
            }
        }

        It "the command that sudo runs keeps the categories LC_ALL stands in for" {
            if (Test-SkipAsRoot -Because "elevation isn't involved when running as root") { return }

            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon"

            $saved = @{}
            foreach ($name in "LANG", "LC_ALL", "LC_CTYPE", "LC_COLLATE") {
                $saved[$name] = [Environment]::GetEnvironmentVariable($name)
            }

            try {
                $env:LANG = "C"
                $env:LC_ALL = "C.UTF-8"
                Remove-Item Env:LC_CTYPE, Env:LC_COLLATE -ErrorAction SilentlyContinue
                Stop-Service -Name "sshd"

                # The first command is the one systemd let the user run, the last the one
                # through sudo. Both hand the service's script the locale it is to keep.
                $recorded = @(Get-Content "$script:logFile.nonmsg")
                $recorded.Count | Should -BeGreaterOrEqual 2
                ($recorded | Select-Object -Unique) -join "," | Should -Be "LC_CTYPE=C.UTF-8,LC_COLLATE=C.UTF-8"
            } finally {
                foreach ($name in "LANG", "LC_ALL", "LC_CTYPE", "LC_COLLATE") {
                    [Environment]::SetEnvironmentVariable($name, $saved[$name])
                }
            }
        }

        It "reports SudoRequired when sudo is not available and the user is not root" {
            if (Test-SkipAsRoot -Because "sudo is not used when running as root") { return }

            $sudoPath = Join-Path $script:shimDir "sudo"
            Move-Item $sudoPath "$sudoPath.bak"
            # restrict PATH to the shim directory so that the host's real sudo is not
            # found either
            $savedPath = $env:PATH
            $env:PATH = $script:shimDir
            try {
                Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon"

                { Stop-Service -Name "sshd" -ErrorAction Stop } |
                    Should -Throw -ErrorId "SudoRequired,Microsoft.PowerShell.Commands.StopServiceCommand"
            } finally {
                Move-Item "$sudoPath.bak" $sudoPath
                $env:PATH = $savedPath
            }
        }

        It "Get-Service -DependentServices lists the services that directly depend on the service" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon`nnetwork.service loaded active running Network" `
                -UnitFilesStdout "sshd.service enabled enabled" `
                -DependencyStdout "network.service sshd.socket`nsysinit.target"

            $dependents = Get-Service -Name "sshd" -DependentServices
            $dependents.Name | Should -Contain "network"
            $dependents.Name | Should -Not -Contain "sysinit"
        }

        It "Get-Service -RequiredServices lists the direct dependencies of the service" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon`nnetwork.service loaded active running Network" `
                -UnitFilesStdout "sshd.service enabled enabled" `
                -DependencyStdout "`nnetwork.service basic.target"

            $required = Get-Service -Name "sshd" -RequiredServices
            $required.Name | Should -Be "network"
        }

        It "the RequiredServices property is available on service objects" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon`nnetwork.service loaded active running Network" `
                -DependencyStdout "network.service"

            # Windows exposes RequiredServices through type data; the Unix type provides
            # the same property directly
            (Get-Service -Name "sshd").RequiredServices.Name | Should -Contain "network"
        }

        It "dependency lookups skip units the service manager does not know" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" `
                -DependencyStdout "missing.service"

            $dependents = @(Get-Service -Name "sshd" -DependentServices)
            $dependents.Count | Should -Be 0
        }

        It "a dependency that was never loaded is asked for by its own name" {
            Reset-ServiceShim -Stdout "parent.service loaded active running Parent" `
                -DependencyStdout "worker@one.service" `
                -ShowStdout "LoadState=loaded`nId=worker@one.service`nActiveState=inactive`nSubState=dead`nDescription=Worker`nUnitFileState="

            # An instance of a template that was never started isn't in the enumeration,
            # but it is what parent.service wants.
            $required = @(Get-Service -Name "parent" -RequiredServices)
            $required.Count | Should -Be 1
            $required[0].Name | Should -Be "worker@one"
            $required[0].Status.ToString() | Should -Be "Stopped"
            (Get-InvocationLog)[-1] | Should -Be "show --property=LoadState,Id,ActiveState,SubState,Description,UnitFileState --no-pager -- worker@one.service"
        }

        It "a copy of a service that was never loaded gets its description too" {
            Reset-ServiceShim -Stdout "parent.service loaded active running Parent" `
                -UnitFilesStdout "cron.service enabled enabled" `
                -DependencyStdout "cron.service" `
                -DescriptionStdout "Id=sshd.service`nDescription=`n`nId=cron.service`nDescription=Time scheduler"

            # The dependency is a copy of a catalog entry that was never loaded, and has no
            # description until one is looked up. The lookup fills in the catalog entry, so
            # the copy has to take the result over.
            $required = @(Get-Service -Name "parent" -RequiredServices)
            $required[0].Name | Should -Be "cron"
            $required[0].Description | Should -Be "Time scheduler"
            $required[0].DisplayName | Should -Be "Time scheduler"
        }

        It "the descriptions of an enumeration are looked up once, also for a unit that has none" {
            Reset-ServiceShim -Stdout "a.service loaded active running A" `
                -UnitFilesStdout "b.service enabled enabled" `
                -DescriptionStdout "Id=a.service`nDescription=`n`nId=b.service`nDescription="

            # 'b' was never loaded, and has no description to be had. Reading for it again
            # and again is still one lookup for the enumeration.
            $services = Get-Service
            foreach ($service in $services) {
                $null = $service.DisplayName
                $null = $service.Description
                $null = $service.DisplayName
            }
            @((Get-InvocationLog) | Where-Object { $_ -match "^show --property=Id,Description" }).Count | Should -Be 1
        }

        It "a description that is being looked up is waited for by another reader" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon" `
                -UnitFilesStdout "cron.service enabled enabled" `
                -DescriptionStdout "Id=sshd.service`nDescription=`n`nId=cron.service`nDescription=Time scheduler" -DescriptionDelay 1

            # The catalog is shared between runspaces. A reader that comes while another is
            # still looking up the descriptions waits for that, rather than taking the
            # services for ones without a description.
            $cron = Get-Service -Name "cron"
            $ps = $null
            try {
                $ps = [PowerShell]::Create()
                $null = $ps.AddScript('param($service) $service.DisplayName').AddArgument($cron)
                $async = $ps.BeginInvoke()

                # wait until the lookup of the other reader is under way
                $marker = "$script:logFile.describing"
                $deadline = [DateTime]::UtcNow.AddSeconds(10)
                while (-not (Test-Path $marker) -and [DateTime]::UtcNow -lt $deadline) {
                    Start-Sleep -Milliseconds 20
                }

                Test-Path $marker | Should -BeTrue
                $seen = $cron.DisplayName
                $async.AsyncWaitHandle.WaitOne(15000) | Should -BeTrue
                $other = @($ps.EndInvoke($async)) -join ","

                "$seen|$other" | Should -Be "Time scheduler|Time scheduler"
            } finally {
                if ($ps) {
                    $ps.Stop()
                    $ps.Dispose()
                }
            }
        }

        It "dependency names are matched case-sensitively" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon`nFOO.service loaded active running Upper foo" `
                -DependencyStdout "foo.service"

            # systemd unit names are case-sensitive: a missing 'foo.service' isn't the
            # distinct, existing 'FOO.service'
            $dependents = @(Get-Service -Name "sshd" -DependentServices)
            $dependents.Count | Should -Be 0
        }

        It "dependency lookups are done once per service object" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon`nnetwork.service loaded active running Network" `
                -DependencyStdout "network.service"

            $service = Get-Service -Name "sshd"
            $null = $service.ServicesDependedOn
            $null = $service.RequiredServices
            $null = $service.ServicesDependedOn

            # RequiredServices is the same lookup as ServicesDependedOn, and a repeated
            # read uses the earlier result
            $log = Get-InvocationLog
            @($log | Where-Object { $_ -match "--property=Wants,Requires" }).Count | Should -Be 1
        }

        It "reading all properties of many services doesn't enumerate the catalog per service" {
            Reset-ServiceShim -Stdout "a.service loaded active running A`nb.service loaded active running B" `
                -DependencyStdout "a.service"

            # dependency lookups use the catalog the services came from
            Get-Service | Select-Object -Property * | Out-Null
            $log = Get-InvocationLog
            @($log | Where-Object { $_ -match "^list-units " }).Count | Should -Be 1
        }

        It "waiting for a status times out with a timeout exception the cmdlets handle" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon"

            # load the assembly that holds the controller type
            $null = Get-Service -Name "sshd"
            $controller = [Microsoft.PowerShell.Commands.UnixServiceController]::new("sshd")
            $thrown = $null
            try {
                $controller.WaitForStatus([System.ServiceProcess.ServiceControllerStatus]::Paused, [TimeSpan]::FromMilliseconds(300))
            } catch {
                $thrown = $_.Exception
            }

            # System.ServiceProcess.TimeoutException can't even be created on Unix; the
            # shared cmdlet code handles System.TimeoutException there
            while ($thrown.InnerException) { $thrown = $thrown.InnerException }
            $thrown.GetType().FullName | Should -Be "System.TimeoutException"
        }

        It "waiting for a status asks the manager first, whatever a saved object says" {
            Reset-ServiceShim -Stdout "sshd.service loaded active running OpenSSH server daemon"
            $saved = Get-Service -Name "sshd"

            # the service is stopped outside of PowerShell
            Reset-ServiceShim -Stdout "sshd.service loaded inactive dead OpenSSH server daemon"
            $thrown = $null
            try {
                $saved.WaitForStatus([System.ServiceProcess.ServiceControllerStatus]::Running, [TimeSpan]::FromMilliseconds(400))
            } catch {
                $thrown = $_.Exception
                while ($thrown.InnerException) { $thrown = $thrown.InnerException }
            }

            # The saved object still says 'running'. The wait doesn't go by that.
            $thrown.GetType().FullName | Should -Be "System.TimeoutException"
        }
    }

    Context "fallback service managers" {
        It "uses launchctl when systemctl is not available" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            Move-Item $systemctlShim "$systemctlShim.bak"
            # restrict PATH to the shim directory so that the real systemctl on the
            # system is not found either
            $env:PATH = $script:shimDir
            try {
                Reset-ServiceShim -Stdout "PID`tStatus`tLabel`n-`t0`tcom.example.stopped`n123`t0`tcom.example.running"

                $services = Get-Service
                ($services | Where-Object { $_.Name -eq "com.example.running" }).Status.ToString() | Should -Be "Running"
                ($services | Where-Object { $_.Name -eq "com.example.stopped" }).Status.ToString() | Should -Be "Stopped"

                # launchd doesn't say in 'launchctl list' how a job is started
                ($services | Where-Object { $_.Name -eq "com.example.running" }).StartType | Should -Be $null

                (Get-InvocationLog)[0] | Should -Be "list"

                Start-Service -Name "com.example.running"
                Stop-Service -Name "com.example.running"
                Restart-Service -Name "com.example.running"

                # mutating operations use the launchd domain of the caller (system for
                # root, the GUI session otherwise) and are sudo-wrapped only when they
                # target the system domain.
                $log = Get-InvocationLog
                $ops = @($log | Where-Object { $_ -match "com\.example\.running" })
                $domain = if ($script:isRoot) { "system" } else { "gui/$script:uid" }
                $ops.Count | Should -Be 3
                $ops[0] | Should -Be "kickstart $domain/com.example.running"
                $ops[1] | Should -Be "kill SIGTERM $domain/com.example.running"
                $ops[2] | Should -Be "kickstart -k $domain/com.example.running"

                # a loaded job without a running process is already stopped: stopping it
                # neither fails ('No such process') nor invokes the manager
                Stop-Service -Name "com.example.stopped" -ErrorAction Stop
                $log = Get-InvocationLog
                @($log | Where-Object { $_ -match "com\.example\.stopped" }).Count | Should -Be 0
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                $env:PATH = $script:testPath
            }
        }

        It "a later piped record sees the state an earlier cmdlet produced under launchd" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            Move-Item $systemctlShim "$systemctlShim.bak"
            $env:PATH = $script:shimDir
            try {
                Reset-ServiceShim -Stdout "PID`tStatus`tLabel`n-`t0`tcom.example.a`n-`t0`tcom.example.b"

                # both are stopped at first. By the time Stop-Service handles the second,
                # Start-Service has started it: the enumeration of the first record must
                # not be reused, it still says that the second is stopped
                Get-Service com.example.a, com.example.b | Start-Service -PassThru | Stop-Service
                $log = Get-InvocationLog
                $kills = @($log | Where-Object { $_ -match "^kill SIGTERM .+/com\.example\.[ab]$" })
                $kills.Count | Should -Be 2
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                $env:PATH = $script:testPath
            }
        }

        It "a saved service that was unloaded since is reported as missing" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            Move-Item $systemctlShim "$systemctlShim.bak"
            $env:PATH = $script:shimDir
            try {
                Reset-ServiceShim -Stdout "PID`tStatus`tLabel`n-`t0`tcom.example.stopped"
                $saved = Get-Service -Name "com.example.stopped"

                # the job was unloaded in the meantime
                Reset-ServiceShim -Stdout "PID`tStatus`tLabel"
                $output = @($saved | Stop-Service -PassThru -ErrorVariable stopErrors -ErrorAction SilentlyContinue)

                # it must not pass for a service that is merely stopped
                $output.Count | Should -Be 0
                @($stopErrors).Count | Should -Be 1
                $stopErrors[0].FullyQualifiedErrorId | Should -Be "CouldNotStopService,Microsoft.PowerShell.Commands.StopServiceCommand"
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                $env:PATH = $script:testPath
            }
        }

        It "targets the launchd domain that launchctl reports for the caller" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            Move-Item $systemctlShim "$systemctlShim.bak"
            $env:PATH = $script:shimDir
            try {
                # 'StandardIO' is what an SSH session reports. Root's 'launchctl list' is the
                # system domain whatever session root's shell is in, so root doesn't go by it.
                Reset-ServiceShim -Stdout "PID`tStatus`tLabel`n123`t0`tcom.example.running" -Domain "StandardIO"

                Start-Service -Name "com.example.running"

                # Such a session runs in the per-user domain rather than in the GUI domain
                # that the UID alone would suggest.
                $domain = if ($script:isRoot) { "system" } else { "user/$script:uid" }
                (Get-InvocationLog)[-1] | Should -Be "kickstart $domain/com.example.running"
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                $env:PATH = $script:testPath
            }
        }

        It "wraps launchd operations in sudo only for the system domain" {
            if (Test-SkipAsRoot -Because "sudo is not used when running as root") { return }

            $systemctlShim = Join-Path $script:shimDir "systemctl"
            Move-Item $systemctlShim "$systemctlShim.bak"
            $env:PATH = $script:shimDir
            try {
                Reset-ServiceShim -Stdout "PID`tStatus`tLabel`n123`t0`tcom.example.running" -Domain "System"

                Start-Service -Name "com.example.running"
                Stop-Service -Name "com.example.running"

                $log = Get-InvocationLog
                @($log | Where-Object { $_ -eq '-n launchctl kickstart system/com.example.running' }).Count | Should -Be 1
                @($log | Where-Object { $_ -eq '-n launchctl kill SIGTERM system/com.example.running' }).Count | Should -Be 1
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                $env:PATH = $script:testPath
            }
        }

        It "stopping a launchd job goes by the manager until the job is gone" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            Move-Item $systemctlShim "$systemctlShim.bak"
            $env:PATH = $script:shimDir
            try {
                Reset-ServiceShim -Stdout "PID`tStatus`tLabel`n123`t0`tcom.example.slow" -Linger 1000

                # 'launchctl kill' only sends the signal. A job that doesn't go is pending,
                # not stopped; -NoWait is what skips waiting for it.
                (Stop-Service -Name "com.example.slow" -NoWait -PassThru).Status.ToString() | Should -Be "StopPending"

                Reset-ServiceShim -Stdout "PID`tStatus`tLabel`n123`t0`tcom.example.slow" -Linger 3

                # A job that needs a moment is waited for: the cmdlet asks the manager until
                # it no longer sees a process.
                Stop-Service -Name "com.example.slow"
                $log = Get-InvocationLog
                $domain = if ($script:isRoot) { "system" } else { "gui/$script:uid" }
                $kill = [Array]::IndexOf([string[]]$log, "kill SIGTERM $domain/com.example.slow")
                $kill | Should -BeGreaterOrEqual 0
                @($log[($kill + 1)..($log.Count - 1)] | Where-Object { $_ -eq "list" }).Count | Should -BeGreaterOrEqual 4
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                $env:PATH = $script:testPath
            }
        }

        It "a launchd job that is gone from the listing once it was asked to stop counts as stopped" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            Move-Item $systemctlShim "$systemctlShim.bak"
            $env:PATH = $script:shimDir
            try {
                # 'launchctl kill' only sends the signal. A job that launchd unloads with its
                # process isn't listed at all any more, not even as one without a process.
                # Nothing is left to stop, so the stop is over rather than failed, whether the
                # cmdlet waits for the job or not. The job itself is gone, so it isn't passed
                # through.
                foreach ($waiting in @(@{}, @{ NoWait = $true })) {
                    Reset-ServiceShim -Stdout "PID`tStatus`tLabel`n123`t0`tcom.example.vanishing" -Vanish

                    $output = @(Stop-Service -Name "com.example.vanishing" -PassThru -ErrorVariable stopErrors -ErrorAction Stop @waiting)
                    $output.Count | Should -Be 0
                    @($stopErrors).Count | Should -Be 0
                    @((Get-InvocationLog) | Where-Object { $_ -match "kill SIGTERM .+/com\.example\.vanishing$" }).Count | Should -Be 1
                }
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                $env:PATH = $script:testPath
            }
        }

        It "a launchd job that goes from the listing while its stop is waited for counts as stopped" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            Move-Item $systemctlShim "$systemctlShim.bak"
            $env:PATH = $script:shimDir
            try {
                # The job keeps its process for two listings after the signal, as one that is
                # shutting down does, and is then gone from the listing rather than listed
                # without its process. The wait ends with that, as it does for a job that is
                # listed as stopped.
                Reset-ServiceShim -Stdout "PID`tStatus`tLabel`n123`t0`tcom.example.slow" -Linger 2 -Vanish

                $output = @(Stop-Service -Name "com.example.slow" -PassThru -ErrorVariable stopErrors -ErrorAction Stop)
                $output.Count | Should -Be 0
                @($stopErrors).Count | Should -Be 0
                @((Get-InvocationLog) | Where-Object { $_ -eq "list" }).Count | Should -BeGreaterOrEqual 3
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                $env:PATH = $script:testPath
            }
        }

        It "Stop-Service fails with the timeout, and doesn't wait for good, when launchd stops answering while it waits for a job" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            Move-Item $systemctlShim "$systemctlShim.bak"
            # The shims and their utilities, with systemctl out of the way: launchd answers.
            $env:PATH = $script:testPath
            try {
                # 'launchctl kill' only sends the signal, and the job keeps its process for a
                # couple of listings. Each listing takes longer than the cmdlet waits for one.
                Reset-ServiceShim -Stdout "PID`tStatus`tLabel`n123`t0`tcom.example.slow" -Linger 2 -ListHang 3

                $watch = [System.Diagnostics.Stopwatch]::StartNew()
                $failure = $null
                try {
                    Stop-Service -Name "com.example.slow" -ErrorAction Stop
                } catch {
                    $failure = $_.Exception
                    while ($failure.InnerException) { $failure = $failure.InnerException }
                }
                $watch.Stop()

                # The wait timed out on a query the manager didn't answer in time. What the
                # cmdlet asks right after, to tell how far the job got, is given the timeout of
                # the wait as well, so one that doesn't answer isn't waited for again.
                $failure | Should -BeOfType [System.TimeoutException]
                $watch.Elapsed.TotalSeconds | Should -BeLessThan 20
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                $env:PATH = $script:testPath
            }
        }

        It "a launchd job that launchd starts again isn't waited for" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            Move-Item $systemctlShim "$systemctlShim.bak"
            $env:PATH = $script:shimDir
            $ps = $null
            $completed = $false
            try {
                Reset-ServiceShim -Stdout "PID`tStatus`tLabel`n123`t0`tcom.example.keepalive" -Relaunch

                # launchd starts a job with KeepAlive again as soon as it goes, with another
                # process. The stop didn't hold, which is to be said, not waited for. The
                # command runs in a runspace of its own, so that a cmdlet that did wait for
                # good fails the test instead of hanging it. Its error is read from the
                # stream of the runspace, which only holds errors that weren't silenced.
                $ps = [PowerShell]::Create()
                $null = $ps.AddScript('Stop-Service -Name com.example.keepalive')
                $async = $ps.BeginInvoke()
                $completed = $async.AsyncWaitHandle.WaitOne(20000)
                $completed | Should -BeTrue
                $ps.Streams.Error.Count | Should -Be 1
                $ps.Streams.Error[0].FullyQualifiedErrorId | Should -Be "StopServiceFailed,Microsoft.PowerShell.Commands.StopServiceCommand"
            } finally {
                if ($ps) {
                    $ps.Stop()
                    $ps.Dispose()
                }

                Move-Item "$systemctlShim.bak" $systemctlShim
                $env:PATH = $script:testPath
            }
        }

        It "a launchd job that is started again after it seemed to be going isn't waited for either" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            Move-Item $systemctlShim "$systemctlShim.bak"
            $env:PATH = $script:shimDir
            $ps = $null
            try {
                Reset-ServiceShim -Stdout "PID`tStatus`tLabel`n123`t0`tcom.example.keepalive" -Linger 2 -Relaunch

                # The job keeps its process for two listings after the signal, as one that is
                # shutting down does, and is then started again with another process. The
                # process the stop was asked for has to stay known that long.
                $ps = [PowerShell]::Create()
                $null = $ps.AddScript('Stop-Service -Name com.example.keepalive')
                $async = $ps.BeginInvoke()
                $async.AsyncWaitHandle.WaitOne(20000) | Should -BeTrue
                $ps.Streams.Error.Count | Should -Be 1
                $ps.Streams.Error[0].FullyQualifiedErrorId | Should -Be "StopServiceFailed,Microsoft.PowerShell.Commands.StopServiceCommand"
            } finally {
                if ($ps) {
                    $ps.Stop()
                    $ps.Dispose()
                }

                Move-Item "$systemctlShim.bak" $systemctlShim
                $env:PATH = $script:testPath
            }
        }

        It "keeps the unit suffix in names and patterns when another manager answers" {
            Reset-ServiceShim -Stdout "PID`tStatus`tLabel`n123`t0`tcom.example.running`n123`t0`tcom.example.service" `
                -FailManager "systemctl"

            # the suffix is a systemd naming detail, and systemd isn't the manager answering
            # here; a launchd label may legitimately end in it
            (Get-Service -Name "com.example.service").Name | Should -Be "com.example.service"
            (Get-Service -Name "*.service").Name | Should -Be "com.example.service"
        }

        It "a wildcard pattern means what it means for the manager of each service" {
            Reset-ServiceShim -Stdout "a.service loaded active running A"
            $systemd = Get-Service -Name "a"

            # systemd's listings fail from here on, and launchd doesn't answer, so sysvinit
            # does. The unit query of the systemd service still answers.
            Reset-ServiceShim -Stdout "a.service loaded active running A" -Stderr "[ + ]  cron" -FailList -FailManager "launchctl"
            $sysv = Get-Service -Name "cron"
            $sysv.Status.ToString() | Should -Be "Running"

            # A sysvinit name doesn't carry the unit suffix, so '*.service' isn't a pattern
            # for it, whatever it means for a systemd service in the same pipeline.
            @($systemd, $sysv) | Stop-Service -Include "*.service"

            $log = Get-InvocationLog
            @($log | Where-Object { $_ -match "stop --no-ask-password -- a\.service$" }).Count | Should -BeGreaterThan 0
            @($log | Where-Object { $_ -match "^(cron stop|-n service cron stop)$" }).Count | Should -Be 0
        }

        It "uses rc-service when systemctl, launchctl and service are not available" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $serviceShim = Join-Path $script:shimDir "service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $serviceShim "$serviceShim.bak"
            $env:PATH = $script:shimDir
            try {
                Reset-ServiceShim -Stdout " * sshd                                                                                    [ started ]`n * cron                                                                                     [ stopped ]`n * legacy                                                                                   [ started 00:12:34 (0) ]" `
                    -RcListStdout "sshd`ncron`nnetmount"

                $services = Get-Service
                ($services | Where-Object { $_.Name -eq "sshd" }).Status.ToString() | Should -Be "Running"
                ($services | Where-Object { $_.Name -eq "cron" }).Status.ToString() | Should -Be "Stopped"

                # OpenRC appends uptime details to the state of supervised services
                ($services | Where-Object { $_.Name -eq "legacy" }).Status.ToString() | Should -Be "Running"

                # 'rc-status' omits installed services that belong to no runlevel; they
                # come from 'rc-service --list' and are reported as stopped
                ($services | Where-Object { $_.Name -eq "netmount" }).Status.ToString() | Should -Be "Stopped"

                # 'rc-status' doesn't say which runlevels start a service
                ($services | Where-Object { $_.Name -eq "sshd" }).StartType | Should -Be $null

                $log = Get-InvocationLog
                $log[0] | Should -Be "--all"
                $log[1] | Should -Be "--list"

                # mutating operations take the service name before the action verb
                Stop-Service -Name "sshd"
                Start-Service -Name "netmount"
                Restart-Service -Name "sshd"

                $log = Get-InvocationLog
                $ops = @($log | Where-Object { $_ -match "sshd stop|netmount start|sshd restart" })
                if ($script:isRoot) {
                    $ops.Count | Should -Be 3
                    $ops[0] | Should -Be "sshd stop"
                    $ops[1] | Should -Be "netmount start"
                    $ops[2] | Should -Be "sshd restart"
                } else {
                    $ops.Count | Should -Be 6
                    $ops[0] | Should -Be "-n rc-service sshd stop"
                    $ops[1] | Should -Be "sshd stop"
                    $ops[2] | Should -Be "-n rc-service netmount start"
                    $ops[3] | Should -Be "netmount start"
                    $ops[4] | Should -Be "-n rc-service sshd restart"
                    $ops[5] | Should -Be "sshd restart"
                }
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$serviceShim.bak" $serviceShim
                $env:PATH = $script:testPath
            }
        }

        It "parses the output of 'service --status-all' written to stderr" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                Reset-ServiceShim -Stderr "[ + ]  sshd`n[ - ]  cron"

                $services = Get-Service
                ($services | Where-Object { $_.Name -eq "sshd" }).Status.ToString() | Should -Be "Running"
                ($services | Where-Object { $_.Name -eq "cron" }).Status.ToString() | Should -Be "Stopped"

                # the wrapper doesn't say which runlevels start a script
                ($services | Where-Object { $_.Name -eq "sshd" }).StartType | Should -Be $null

                (Get-InvocationLog)[0] | Should -Be "--status-all"

                # mutating operations take the service name before the action verb. The state
                # is asked about before a stop, so those queries aren't counted here.
                Restart-Service -Name "sshd"
                Stop-Service -Name "sshd"

                $log = Get-InvocationLog
                $ops = @($log | Where-Object { $_ -match "sshd (restart|stop)$" })
                if ($script:isRoot) {
                    $ops.Count | Should -Be 2
                    $ops[0] | Should -Be "sshd restart"
                    $ops[1] | Should -Be "sshd stop"
                } else {
                    $ops.Count | Should -Be 4
                    $ops[0] | Should -Be "-n service sshd restart"
                    $ops[1] | Should -Be "sshd restart"
                    $ops[2] | Should -Be "-n service sshd stop"
                    $ops[3] | Should -Be "sshd stop"
                }
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "stops a sysvinit service whose status is unknown" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                # '[ ? ]' means that the script has no 'status' action: the service may
                # well be running, so it must still be stopped
                Reset-ServiceShim -Stderr "[ ? ]  apparmor`n[ - ]  cron"

                (Get-Service | Where-Object { $_.Name -eq "apparmor" }).Status.ToString() | Should -Be "Stopped"

                Stop-Service -Name "apparmor" -ErrorAction Stop
                Stop-Service -Name "cron" -ErrorAction Stop

                # only the manager's own entry is counted: on non-root runs the sudo shim
                # logs the wrapped command as well
                $log = Get-InvocationLog
                @($log | Where-Object { $_ -match "^apparmor stop$" }).Count | Should -Be 1

                # a service that is known to be stopped isn't stopped again
                @($log | Where-Object { $_ -match "cron stop$" }).Count | Should -Be 0
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "a service whose status the manager didn't say is told apart from one that is stopped" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                # '[ ? ]' means that the script has no 'status' action. The service may well
                # be running: its status is unknown, which isn't the same as stopped, even
                # though Status says Stopped, as the service wrapper does.
                Reset-ServiceShim -Stderr "[ ? ]  apparmor`n[ - ]  cron"

                $services = Get-Service
                ($services | Where-Object { $_.Name -eq "apparmor" }).StatusKnown | Should -Be $false
                ($services | Where-Object { $_.Name -eq "cron" }).StatusKnown | Should -Be $true

                # A script can go by it where the status alone doesn't tell.
                @(($services | Where-Object { -not $_.StatusKnown }).Name) | Should -Be "apparmor"
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "a sysvinit pipeline refreshes one service at a time" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                Reset-ServiceShim -Stderr "[ + ]  sshd`n[ + ]  cron`n[ - ]  netmount"

                Get-Service | Stop-Service -ErrorAction Stop

                # 'service --status-all' runs the status action of every installed init
                # script. Each record is refreshed by running the one of its own service,
                # so that a pipeline over many services stays linear.
                $log = Get-InvocationLog
                @($log | Where-Object { $_ -eq "--status-all" }).Count | Should -Be 1
                @($log | Where-Object { $_ -eq "sshd status" }).Count | Should -Be 1
                @($log | Where-Object { $_ -eq "cron status" }).Count | Should -Be 1
                @($log | Where-Object { $_ -eq "netmount status" }).Count | Should -Be 1
                @($log | Where-Object { $_ -eq "sshd stop" }).Count | Should -Be 1
                @($log | Where-Object { $_ -eq "cron stop" }).Count | Should -Be 1

                # a service that is already stopped isn't stopped again
                @($log | Where-Object { $_ -eq "netmount stop" }).Count | Should -Be 0

                # the wording of a status answer is read, so each query runs with an English
                # locale: the listing's, whose scripts say what they like, and one per record
                (Get-Content "$script:logFile.locale") -join "," | Should -Be "C,C,C,C"
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "a later pipeline record sees the state an earlier cmdlet produced under sysvinit" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                Reset-ServiceShim -Stderr "[ - ]  a`n[ - ]  b"

                # both are stopped at first. By the time Stop-Service handles the second,
                # Start-Service has started it: the enumeration of the first record must
                # not be reused, it still says that the second is stopped
                Get-Service a, b | Start-Service -PassThru | Stop-Service

                $log = Get-InvocationLog
                @($log | Where-Object { $_ -eq "a stop" }).Count | Should -Be 1
                @($log | Where-Object { $_ -eq "b stop" }).Count | Should -Be 1
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "a name piped later isn't resolved to a differently cased service of an earlier record" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                $first = "[ + ]  FOO"
                $both = "[ + ]  FOO`n[ + ]  foo"
                Reset-ServiceShim -Stderr $first

                # 'foo' is installed while the pipeline runs, before its name arrives. The
                # listing of the first record only knows 'FOO'.
                'FOO', 'foo' | ForEach-Object {
                    if ($_ -ceq "foo") { $env:PS_SERVICE_SHIM_STDERR = $both }
                    $_
                } | Stop-Service -ErrorAction Stop

                # The name is looked up again in the listing of its own record, so 'foo' is
                # stopped, and 'FOO' isn't stopped once more in its place.
                $log = Get-InvocationLog
                @($log | Where-Object { $_ -ceq "foo stop" }).Count | Should -Be 1
                @($log | Where-Object { $_ -ceq "FOO stop" }).Count | Should -Be 1
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "a literal filter names a service that came into being after the first record" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                $first = "[ + ]  a"
                $both = "[ + ]  a`n[ + ]  b"
                Reset-ServiceShim -Stderr $first

                # The producer installs 'b' and yields it after the first record. Each
                # record is brought up to date by the service manager as it is processed,
                # which is what the filter goes by: a listing of an earlier record doesn't
                # know 'b' yet, and none is taken for the filter.
                'a', 'b' | ForEach-Object {
                    if ($_ -eq "b") { $env:PS_SERVICE_SHIM_STDERR = $both }
                    Get-Service -Name $_
                } | Stop-Service -Exclude b -ErrorAction Stop

                $log = Get-InvocationLog
                @($log | Where-Object { $_ -eq "a stop" }).Count | Should -Be 1
                @($log | Where-Object { $_ -eq "b stop" }).Count | Should -Be 0

                # one listing per record of the producer, and that's all
                @($log | Where-Object { $_ -eq "--status-all" }).Count | Should -Be 2
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "a literal of another case is settled by the listing of the service's own manager" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                $table = "[ + ]  FOO`n[ + ]  foo"
                Reset-ServiceShim -Stderr $table
                $saved = Get-Service FOO, foo

                # systemd is installed again in the meantime. It answers the cmdlet from now
                # on, with no service of its own.
                Move-Item "$systemctlShim.bak" $systemctlShim
                $env:PATH = $script:testPath
                Reset-ServiceShim -Stdout "" -Stderr $table

                # '-Include FOO' names the service of that exact name, as -Name does, and not
                # the one of another case, whatever manager answers the cmdlet.
                $saved | Stop-Service -Include FOO -ErrorAction Stop

                $log = Get-InvocationLog
                @($log | Where-Object { $_ -cmatch "^FOO stop$" }).Count | Should -Be 1
                @($log | Where-Object { $_ -cmatch "^foo stop$" }).Count | Should -Be 0
            } finally {
                if (Test-Path "$systemctlShim.bak") { Move-Item "$systemctlShim.bak" $systemctlShim }
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "a status action that says the service is dead has it stopped, as one that says it isn't running" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                # The LSB has the status action exit with 1 or 2 when the service is dead,
                # with its pid file or lock file left behind, and with 3 when it's stopped.
                foreach ($code in 1, 2) {
                    Reset-ServiceShim -Stderr "[ + ]  apparmor`n[ + ]  cron" -StatusExit "apparmor=$code"

                    Stop-Service -Name "apparmor" -ErrorAction Stop

                    # The service is stopped, so nothing is asked of the manager for it, and
                    # elevation isn't asked for either.
                    @((Get-InvocationLog) | Where-Object { $_ -match "apparmor stop$" }).Count | Should -Be 0
                }
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "reads what the status actions said, as Red Hat's wrapper lists them" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                [string[]]$scripts = Get-HostInitScripts
                if (-not $scripts) {
                    Set-ItResult -Skipped -Because "fewer than two init scripts on this host"
                    return
                }

                # Debian's wrapper lists the services in brackets. Red Hat's passes on what
                # the status action of each script said, in its helper's words.
                Reset-ServiceShim -Stderr "$($scripts[0]) (pid  1234) is running...`n$($scripts[1]) is stopped"

                $services = Get-Service
                ($services | Where-Object { $_.Name -eq $scripts[0] }).Status.ToString() | Should -Be "Running"
                ($services | Where-Object { $_.Name -eq $scripts[1] }).Status.ToString() | Should -Be "Stopped"

                # The running one is stopped, by the wrapper, and the stopped one left alone.
                # Only the wrapper's own entry is counted: on non-root runs the sudo shim
                # logs the wrapped command as well.
                Stop-Service -Name $scripts[0], $scripts[1] -ErrorAction Stop
                $log = Get-InvocationLog
                @($log | Where-Object { $_ -cmatch ("^" + [regex]::Escape($scripts[0]) + " stop$") }).Count | Should -Be 1
                @($log | Where-Object { $_ -cmatch ("^" + [regex]::Escape($scripts[1]) + " stop$") }).Count | Should -Be 0
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "the listing of sysvinit runs with an English locale, as its wording is read" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                # What the scripts' status actions say is read, for the listing as for the
                # status query of one service.
                Reset-ServiceShim -Stderr "[ + ]  sshd"
                $null = Get-Service

                (Get-Content "$script:logFile.locale") -join "," | Should -Be "C"
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "a script is a service under its own name, whatever its status action calls it, as Red Hat's wrapper lists them" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                # The scripts of sysvinit are the files of the directory the wrapper runs
                # them from. This host's are read here, their names alone.
                [string[]]$scripts = Get-HostInitScripts
                if (-not $scripts) {
                    Set-ItResult -Skipped -Because "fewer than two init scripts on this host"
                    return
                }

                # Red Hat's wrapper passes on what the status action of each script said. A
                # script calls its service what it likes, and says what it likes: in the words
                # of Red Hat's helper, or in others.
                $listing = "$($scripts[1]) status unknown due to insufficient privileges.`n" +
                    "appd (pid  1234) is running...`n$($scripts[0]) dead but pid file exists`nuhavenoidea what this says"
                Reset-ServiceShim -Stderr $listing

                $services = @(Get-Service)

                # Every script is a service, under its own name, and nothing else is one.
                [string[]]$names = @($services | ForEach-Object { $_.Name })
                [Array]::Sort($names, [StringComparer]::Ordinal)
                $names | Should -Be $scripts

                # What was said in words the helper uses is taken as the status. The others
                # are of unknown status, which is told apart from stopped.
                ($services | Where-Object { $_.Name -eq $scripts[0] }).Status.ToString() | Should -Be "Stopped"
                ($services | Where-Object { $_.Name -eq $scripts[0] }).StatusKnown | Should -Be $true
                @($services | Where-Object { $_.Name -ne $scripts[0] -and $_.StatusKnown }).Count | Should -Be 0

                # A service of unknown status is acted on all the same: its script is asked.
                # Only the wrapper's own entry is counted: on non-root runs the sudo shim
                # logs the wrapped command as well.
                Stop-Service -Name $scripts[1] -ErrorAction SilentlyContinue
                $stop = "^" + [regex]::Escape($scripts[1]) + " stop$"
                @((Get-InvocationLog) | Where-Object { $_ -cmatch $stop }).Count | Should -Be 1
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "a name the service wrapper would read as an option isn't passed on to it" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                # The wrapper takes the name of the script before the action. One that starts
                # with a dash it reads as an option of its own: '--status-all stop' lists the
                # services and reports success, without stopping anything.
                Reset-ServiceShim -Stderr "[ + ]  --status-all"
                $controller = [Microsoft.PowerShell.Commands.UnixServiceController]::new("--status-all")

                $failure = $null
                try {
                    $controller.Stop()
                } catch {
                    $failure = $_.Exception
                    while ($failure.InnerException) { $failure = $failure.InnerException }
                }

                $failure | Should -BeOfType [System.InvalidOperationException]
                @((Get-InvocationLog) | Where-Object { $_ -ceq "--status-all stop" }).Count | Should -Be 0
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "a sysvinit service whose script has no status action is of unknown status, and is stopped all the same" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                Reset-ServiceShim -Stderr "[ ? ]  apparmor`n[ + ]  sshd"

                Get-Service | Stop-Service -ErrorAction Stop

                $log = Get-InvocationLog
                @($log | Where-Object { $_ -eq "apparmor status" }).Count | Should -Be 1
                @($log | Where-Object { $_ -eq "sshd status" }).Count | Should -Be 1

                # one status action per record, and only the enumeration of Get-Service: the
                # usage the script answers with says that its status is unknown
                @($log | Where-Object { $_ -eq "--status-all" }).Count | Should -Be 1

                # a service of unknown status is stopped all the same
                @($log | Where-Object { $_ -eq "apparmor stop" }).Count | Should -Be 1
                @($log | Where-Object { $_ -eq "sshd stop" }).Count | Should -Be 1
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "a saved sysvinit service whose script was removed since is reported as missing" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                Reset-ServiceShim -Stderr "[ + ]  sshd"
                $saved = Get-Service -Name "sshd"

                # the init script was removed in the meantime
                Reset-ServiceShim -Stderr "[ + ]  cron"
                $output = @($saved | Stop-Service -PassThru -ErrorVariable stopErrors -ErrorAction SilentlyContinue)

                # it must not pass for a service that is merely stopped
                $output.Count | Should -Be 0
                @($stopErrors).Count | Should -Be 1
                $stopErrors[0].FullyQualifiedErrorId | Should -Be "CouldNotStopService,Microsoft.PowerShell.Commands.StopServiceCommand"
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "a status action that doesn't say leaves the status unknown, and the service is stopped" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                Reset-ServiceShim -Stderr "[ + ]  sshd`n[ - ]  apparmor" -StatusExit "apparmor=4"

                Get-Service | Stop-Service -ErrorAction Stop

                $log = Get-InvocationLog
                @($log | Where-Object { $_ -eq "apparmor status" }).Count | Should -Be 1

                # The 4 of the LSB means that the status is unknown, which isn't 'stopped':
                # one enumeration, for Get-Service, and the service is stopped all the same
                @($log | Where-Object { $_ -eq "--status-all" }).Count | Should -Be 1
                @($log | Where-Object { $_ -eq "apparmor stop" }).Count | Should -Be 1
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "a status action that exits 0 without a word doesn't say that the service stopped" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                Reset-ServiceShim -Stderr "[ - ]  cron" -StatusSilent "cron"

                Get-Service | Stop-Service -ErrorAction Stop

                # The wrapper shows the service as stopped, as it takes a silent status action
                # for one. The action doesn't say so: LSB has 0 for running. So the service is
                # of unknown status, and the stop isn't skipped.
                @((Get-InvocationLog) | Where-Object { $_ -eq "cron stop" }).Count | Should -Be 1
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "a sysvinit service that an enumeration shows as stopped is asked about before the stop is skipped" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                Reset-ServiceShim -Stderr "[ - ]  cron" -StatusSilent "cron"

                Stop-Service -Name "cron"

                # The wrapper shows the service as stopped, as it takes a silent status action
                # for one. The action doesn't say so. So the stop isn't skipped, also for a
                # service that is given by name.
                @((Get-InvocationLog) | Where-Object { $_ -eq "cron stop" }).Count | Should -Be 1
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "a saved sysvinit service of unknown status whose script is gone isn't stopped" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                Reset-ServiceShim -Stderr "[ ? ]  apparmor"
                $saved = Get-Service -Name "apparmor"

                # the script is gone by now
                Reset-ServiceShim -Stderr "[ + ]  cron"
                $output = @($saved | Stop-Service -PassThru -ErrorVariable stopErrors -ErrorAction SilentlyContinue)

                # That's reported as the service being gone. The manager isn't asked to stop
                # a service of unknown status that isn't there any more.
                $output.Count | Should -Be 0
                @($stopErrors).Count | Should -Be 1
                $stopErrors[0].FullyQualifiedErrorId | Should -Be "CouldNotStopService,Microsoft.PowerShell.Commands.StopServiceCommand"
                @((Get-InvocationLog) | Where-Object { $_ -eq "apparmor stop" }).Count | Should -Be 0
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "a saved sysvinit service whose script is back is a service again" {
            $systemctlShim = Join-Path $script:shimDir "systemctl"
            $launchctlShim = Join-Path $script:shimDir "launchctl"
            $rcServiceShim = Join-Path $script:shimDir "rc-service"
            Move-Item $systemctlShim "$systemctlShim.bak"
            Move-Item $launchctlShim "$launchctlShim.bak"
            Move-Item $rcServiceShim "$rcServiceShim.bak"
            $env:PATH = $script:shimDir
            try {
                Reset-ServiceShim -Stderr "[ + ]  sshd"
                $saved = Get-Service -Name "sshd"

                # the script is gone for a while
                Reset-ServiceShim -Stderr "[ + ]  cron"
                $saved.Refresh()

                # and then it is back
                Reset-ServiceShim -Stderr "[ + ]  sshd"
                $saved.Refresh()
                $saved.Status.ToString() | Should -Be "Running"

                Stop-Service -InputObject $saved
                @((Get-InvocationLog) | Where-Object { $_ -eq "sshd stop" }).Count | Should -Be 1
            } finally {
                Move-Item "$systemctlShim.bak" $systemctlShim
                Move-Item "$launchctlShim.bak" $launchctlShim
                Move-Item "$rcServiceShim.bak" $rcServiceShim
                $env:PATH = $script:testPath
            }
        }

        It "uses the next service manager when systemd is installed but not running" {
            # the system domain keeps the expectation below the same for root and non-root
            # runs: as root the operation runs directly, otherwise through the sudo shim
            Reset-ServiceShim -Stdout "PID`tStatus`tLabel`n123`t0`tcom.example.running" -Domain "System" `
                -FailManager "systemctl" -FailMessage "System has not been booted with systemd (init system). Can't operate."

            # 'systemctl' is present on systems that don't run systemd, such as some WSL
            # distributions and containers; enumeration continues with the next manager
            $services = Get-Service
            ($services | Where-Object { $_.Name -eq "com.example.running" }).Status.ToString() | Should -Be "Running"
            $log = Get-InvocationLog
            $log[0] | Should -Be "list-units --type=service --all --plain --no-legend --no-pager"
            $log[1] | Should -Be "list"

            # operations use the manager that answered, not the one that is preferred
            Stop-Service -Name "com.example.running" -ErrorAction Stop
            $log = Get-InvocationLog
            [Array]::IndexOf([string[]]$log, "kill SIGTERM system/com.example.running") | Should -BeGreaterOrEqual 0
        }

        It "throws a terminating error when no service manager is found" {
            $savedPath = $env:PATH
            try {
                $env:PATH = $script:emptyDir

                { Get-Service -ErrorAction Stop } |
                    Should -Throw -ErrorId "NoServiceManagerFound,Microsoft.PowerShell.Commands.GetServiceCommand"

                # named invocations must also report the missing manager, not a missing service
                { Get-Service -Name "sshd" -ErrorAction Stop } |
                    Should -Throw -ErrorId "NoServiceManagerFound,Microsoft.PowerShell.Commands.GetServiceCommand"

                # every service cmdlet translates the missing manager the same way
                { Start-Service -Name "sshd" -ErrorAction Stop } |
                    Should -Throw -ErrorId "NoServiceManagerFound,Microsoft.PowerShell.Commands.StartServiceCommand"
                { Stop-Service -Name "sshd" -ErrorAction Stop } |
                    Should -Throw -ErrorId "NoServiceManagerFound,Microsoft.PowerShell.Commands.StopServiceCommand"
                { Restart-Service -Name "sshd" -ErrorAction Stop } |
                    Should -Throw -ErrorId "NoServiceManagerFound,Microsoft.PowerShell.Commands.RestartServiceCommand"
            } finally {
                $env:PATH = $savedPath
            }
        }

        It "skips non-executable manager commands during discovery" {
            # a file without any execute bit can't be executed, not even by root
            $dir = Join-Path $script:shimDir "nonexec"
            New-Item -ItemType Directory -Path $dir -Force | Out-Null
            Copy-Item (Join-Path $script:shimDir "systemctl") (Join-Path $dir "systemctl")
            $null = & chmod -x (Join-Path $dir "systemctl")
            $savedPath = $env:PATH
            $env:PATH = $dir
            try {
                # a file without the execute bit is not a usable manager command; discovery
                # must skip it and report the missing manager instead of failing to launch
                { Get-Service -Name "sshd" -ErrorAction Stop } |
                    Should -Throw -ErrorId "NoServiceManagerFound,Microsoft.PowerShell.Commands.GetServiceCommand"
            } finally {
                $env:PATH = $savedPath
                Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
            }
        }
    }

    Context "cancellation and output draining" {
        It "a cmdlet instance that is never run registers no invocation" {
            # The invocations that run are kept in a static table of the controller, which a
            # pipeline stop goes by. An instance that is constructed and never run isn't
            # disposed of either, so one that registered as it was constructed would stay
            # in the table for good.
            $null = Get-Command Stop-Service
            $flags = [System.Reflection.BindingFlags]"Static,NonPublic"
            $live = [Microsoft.PowerShell.Commands.UnixServiceController].GetField("s_liveInvocations", $flags).GetValue($null)
            $before = $live.Count

            1..3 | ForEach-Object { $null = New-Object Microsoft.PowerShell.Commands.StopServiceCommand }
            $live.Count | Should -Be $before

            # One that runs is registered while it does, and isn't once it's done.
            Stop-Service -Name "nosuchservice" -ErrorAction SilentlyContinue
            $live.Count | Should -Be $before
        }

        It "cancels a blocking service manager command when the pipeline is stopped" {
            $dir = Join-Path $script:shimDir "blocking"
            $entered = Join-Path $dir "entered"
            New-Item -ItemType Directory -Path $dir -Force | Out-Null
            # the marker file shows that the stop command reached its blocking part
            $blockingBody = @'
#!/bin/bash
case "$1" in
    list-unit-files) exit 0 ;;
    list-units) printf 'blocking.service loaded active running Blocking\n'; exit 0 ;;
    show) printf 'LoadState=loaded\nId=blocking.service\nActiveState=active\nSubState=running\nDescription=Blocking\nUnitFileState=\n'; exit 0 ;;
    stop) : > "__ENTERED__"; sleep 60 ;;
    *) exit 0 ;;
esac
'@
            $shimPath = Join-Path $dir "systemctl"
            Set-Content -Path $shimPath -Value (($blockingBody.Replace("__ENTERED__", $entered)) -replace "`r", "")
            $null = & chmod +x $shimPath
            $savedPath = $env:PATH
            # prepend the blocking directory so the shim's `sleep` and the sudo shim stay
            # available; a full restriction would fail the command before it blocks
            $env:PATH = "$dir$([System.IO.Path]::PathSeparator)$savedPath"
            $ps = $null
            $completed = $false
            try {
                $ps = [PowerShell]::Create()
                $null = $ps.AddScript('Stop-Service -Name blocking -WarningAction SilentlyContinue -ErrorAction SilentlyContinue')
                $async = $ps.BeginInvoke()

                # wait until the stop command is known to block, and make sure the
                # invocation is still running: otherwise it ended for another reason and
                # the test would pass without exercising cancellation
                $deadline = [DateTime]::UtcNow.AddSeconds(15)
                while (-not (Test-Path $entered) -and [DateTime]::UtcNow -lt $deadline) {
                    Start-Sleep -Milliseconds 100
                }
                Test-Path $entered | Should -BeTrue
                $async.IsCompleted | Should -BeFalse

                # request the stop asynchronously so the bounded wait below can detect a
                # missing cancellation instead of blocking on it
                $null = $ps.BeginStop($null, $null)
                $completed = $async.AsyncWaitHandle.WaitOne(15000)
                $completed | Should -BeTrue
                $ps.InvocationStateInfo.State | Should -BeIn @("Completed", "Stopped")
            } finally {
                if ($ps) {
                    if ($completed) {
                        $ps.Stop()
                    }

                    $ps.Dispose()
                }

                $env:PATH = $savedPath
                Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
            }
        }

        It "does not wait for a background child that keeps the manager's pipes open" {
            $dir = Join-Path $script:shimDir "pipes"
            New-Item -ItemType Directory -Path $dir -Force | Out-Null
            $pipesBody = @'
#!/bin/bash
case "$1" in
    list-unit-files|show) exit 0 ;;
    list-units)
        printf 'inherited.service loaded active running Inherited\n'
        # a daemon started in the background inherits the output pipes of the script
        sleep 60 &
        exit 0 ;;
    *) exit 0 ;;
esac
'@
            $shimPath = Join-Path $dir "systemctl"
            Set-Content -Path $shimPath -Value ($pipesBody -replace "`r", "")
            $null = & chmod +x $shimPath
            $savedPath = $env:PATH
            $env:PATH = "$dir$([System.IO.Path]::PathSeparator)$savedPath"
            $ps = $null
            $completed = $false
            try {
                $ps = [PowerShell]::Create()
                $null = $ps.AddScript('Get-Service')
                $async = $ps.BeginInvoke()
                # the manager itself exits right away; the cmdlet must not wait for the
                # child that inherited its pipes
                $completed = $async.AsyncWaitHandle.WaitOne(15000)
                $completed | Should -BeTrue
                $result = $ps.EndInvoke($async)

                # the output received before the manager exited is kept
                @($result).Count | Should -Be 1
                $result[0].Name | Should -Be "inherited"
            } finally {
                if ($ps) {
                    if ($completed) {
                        $ps.Stop()
                    }

                    $ps.Dispose()
                }

                $env:PATH = $savedPath
                Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
            }
        }
    }

    Context "aliases" {
        It "gsv, sasv and spsv are available on Unix" {
            (Get-Alias gsv).Definition | Should -Be "Get-Service"
            (Get-Alias sasv).Definition | Should -Be "Start-Service"
            (Get-Alias spsv).Definition | Should -Be "Stop-Service"
        }
    }
}

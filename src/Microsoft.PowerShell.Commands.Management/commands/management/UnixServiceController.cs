// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

#nullable enable

#if UNIX

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel; // Win32Exception
using System.Diagnostics; // Process
using System.Globalization;
using System.IO; // Path, File
using System.Management.Automation; // PSObject
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Microsoft.PowerShell.Commands
{
    /// <summary>
    /// The Unix service managers supported by the service cmdlets.
    /// </summary>
    internal enum ServiceManagerKind
    {
        /// <summary>systemd, managed through 'systemctl'.</summary>
        Systemd,

        /// <summary>launchd, managed through 'launchctl'.</summary>
        LaunchD,

        /// <summary>sysvinit or a compatible init system, managed through the generic 'service' wrapper.</summary>
        SysVInit,

        /// <summary>OpenRC, managed through 'rc-service'.</summary>
        OpenRC,
    }

    /// <summary>
    /// Unix implementation of the service-controller surface used by the service
    /// cmdlets (Get/Start/Stop/Restart-Service). On Windows builds this type does
    /// not exist and Service.cs uses System.ServiceProcess.ServiceController; in
    /// Service.cs an alias maps the unqualified name to this type on Unix so the
    /// shared cmdlet implementation works unchanged.
    /// <para>
    /// Operations are performed through the init system's service manager,
    /// discovered in this order: systemctl (systemd), launchctl (macOS),
    /// service (sysvinit) and rc-service (OpenRC). Mutating operations are
    /// wrapped with <c>sudo -n</c> when they need elevation and the process isn't
    /// running as root.
    /// </para>
    /// </summary>
    public sealed class UnixServiceController : IDisposable
    {
        private const string ServiceSuffix = ".service";

        private const string SudoDiagnosticPrefix = "sudo:";

        /// <summary>The launchd domain of system-wide daemons, which needs elevation.</summary>
        private const string SystemLaunchDomain = "system";

        /// <summary>
        /// How long output is still collected after the manager exited. A daemon started by
        /// an init script can inherit the pipes and keep them open long after the script is done.
        /// </summary>
        private static readonly TimeSpan StreamDrainTimeout = TimeSpan.FromSeconds(1);

        private static readonly (string ControlCommand, string StatusCommand, ServiceManagerKind Kind)[] ManagerCandidates =
        {
            ("systemctl", "systemctl", ServiceManagerKind.Systemd),
            ("launchctl", "launchctl", ServiceManagerKind.LaunchD),
            ("service", "service", ServiceManagerKind.SysVInit),
            ("rc-service", "rc-status", ServiceManagerKind.OpenRC),
        };

        private static readonly ConcurrentDictionary<Guid, Process> s_activeProcesses = new();
        private static readonly ConcurrentDictionary<Guid, CancellationTokenSource> s_cancellationSources = new();
        private static readonly ConcurrentDictionary<Guid, byte> s_liveInvocations = new();

        // How many commands have changed a service through a controller. A controller
        // compares it with the count when the manager last told it its state.
        private static int s_mutations;

        private bool _resolved;
        private bool _exists = true;

        // Whether the name was typed by a user, which allows the Windows-style lookup that
        // isn't case-sensitive. A name reported by the manager is only matched exactly.
        private bool _nameFromUser;

        // Whether a stop was asked for that the manager hasn't reported as finished. Only
        // launchd needs this: its stop command doesn't wait.
        private bool _stopPending;

        // The process the pending stop was asked of, as the manager listed it. launchd
        // starts a job with KeepAlive again as soon as it goes, with another process.
        private int? _stopPendingProcessId;

        // Whether the status is the one assumed after a command of this controller
        // succeeded, rather than the manager's. A wait right after a start or stop goes by
        // it, so that a oneshot unit that has completed isn't taken for a failed start.
        private bool _statusAssumed;

        // Whether the status is what the 'status' action of a sysvinit script said, rather
        // than what an enumeration made of its exit code.
        private bool _statusFromAction;

        // What bounds the commands asked for: those of a wait for a status, and the first
        // one after a wait that a query didn't answer in time.
        private CommandBound _commandBound;

        // The count of commands that changed a service through a controller when the manager
        // last told this controller what state the service is in. A state asked for before
        // another service was changed may be old: dependencies go down with a stop.
        private int _stateAskedAt = -1;

        // Whether the manager told this controller its state for the pipeline record it's in.
        // Such a state is as good as one asked for right then. One asked for at another time
        // isn't, whatever changed the service since, also outside of PowerShell.
        private bool _askedForRecord;

        // Whether Stop() is to ask the manager for the stop without waiting for it, as the
        // cmdlets want for -NoWait where the manager can queue the stop.
        internal bool StopWithoutWaiting { get; set; }

        // Whether the last stop was only queued with the manager, so that what it says of
        // the service isn't the state yet.
        internal bool StopWasQueued { get; private set; }

        // Whether the service vanished from the manager while this controller was waiting
        // for its stop to complete. The stop is over then, and the status is reported as
        // stopped for as long as the wait goes on, while the service stays gone.
        private bool _vanishedWhileStopping;

        private string _displayName = string.Empty;
        private string? _description;
        private ServiceControllerStatus _status;
        private PSObject? _displayMemberSet;
        private UnixServiceController[]? _dependentServices;
        private UnixServiceController[]? _servicesDependedOn;
        private Catalog? _catalog;

        /// <summary>
        /// The services reported by one enumeration. They share it, so that resolving a
        /// name or a dependency against it doesn't enumerate the manager again.
        /// </summary>
        private sealed class Catalog
        {
            internal Catalog(UnixServiceController[] services)
            {
                Services = services;
            }

            internal UnixServiceController[] Services { get; }

            // Whether the descriptions of the units that weren't loaded were looked up.
            internal bool DescriptionsLoaded { get; set; }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="UnixServiceController"/> class
        /// for the specified service. Reading <see cref="Status"/> throws
        /// <see cref="InvalidOperationException"/> when the service does not exist.
        /// </summary>
        /// <param name="serviceName">The service name, with or without the '.service' suffix.</param>
        public UnixServiceController(string serviceName)
            : this(serviceName, ownerToken: null)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="UnixServiceController"/> class
        /// for the specified service on behalf of a running cmdlet invocation.
        /// </summary>
        /// <param name="serviceName">The service name, with or without the '.service' suffix.</param>
        /// <param name="ownerToken">The invocation token used to correlate commands launched
        /// during resolution with the owning cmdlet run for cancellation.</param>
        /// <exception cref="ArgumentException"><paramref name="serviceName"/> is null, empty
        /// or whitespace only. Nothing is asked of a service manager for such a name.</exception>
        internal UnixServiceController(string serviceName, Guid? ownerToken)
        {
            if (string.IsNullOrWhiteSpace(serviceName))
            {
                // As on Windows, where an empty name is refused by ServiceController.
                throw new ArgumentException("The name of a service can't be null, empty or whitespace only.", nameof(serviceName));
            }

            Name = serviceName.Trim();
            OwnerToken = ownerToken;
            _nameFromUser = true;
            Resolve();
            AttachDisplaySettings();
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="UnixServiceController"/> class
        /// for population by the service parser.
        /// </summary>
        internal UnixServiceController()
        {
            // The parser populates all properties right after construction,
            // so lazy resolution is disabled for such instances.
            _resolved = true;
        }

        /// <summary>Gets the name of the service (without the '.service' suffix on systemd).</summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>Gets the name of the service. Same as <see cref="Name"/> on Unix.</summary>
        public string ServiceName => Name;

        /// <summary>
        /// Gets or sets the invocation token that correlates this instance with the service
        /// cmdlet run that owns it, so a pipeline stop cancels the commands launched for it.
        /// Tokens of invocations that are no longer running are ignored, so work performed
        /// through a controller that outlived its cmdlet is treated as transient.
        /// </summary>
        internal Guid? OwnerToken { get; set; }

        /// <summary>Gets or sets the service manager that reported this service.</summary>
        internal ServiceManagerKind ManagerKind { get; set; } = ServiceManagerKind.Systemd;

        /// <summary>Gets the display name of the service.</summary>
        public string DisplayName
        {
            get
            {
                LoadMissingDescription();
                return _displayName;
            }

            internal set
            {
                _displayName = value;
            }
        }

        /// <summary>Gets the machine the service resides on (always the local machine).</summary>
        public string MachineName => ".";

        /// <summary>
        /// Gets the status of the service, mapped onto the
        /// <see cref="ServiceControllerStatus"/> values also used on Windows.
        /// Throws <see cref="InvalidOperationException"/> when the service does not exist.
        /// </summary>
        public ServiceControllerStatus Status
        {
            get
            {
                Resolve();
                if (!_exists && !_vanishedWhileStopping)
                {
                    throw new InvalidOperationException(
                        FormatMessage(ServiceResources.NoServiceFoundForGivenName, Name));
                }

                return CurrentStatus;
            }

            internal set
            {
                _status = value;
            }
        }

        /// <summary>Whether the manager knows the service, as far as this controller knows.</summary>
        internal bool Exists => _exists;

        /// <summary>
        /// Whether systemd knows the unit as one of its own, and not just as an instance a
        /// template can provide. Such an instance has no unit file of its own, and isn't
        /// running: 'worker@one.service.service' for the template 'worker@.service'.
        /// </summary>
        private bool IsUnitOfItsOwn => !string.IsNullOrEmpty(UnitFileState) || Status != ServiceControllerStatus.Stopped;

        /// <summary>The status as the manager reported it, with a stop that is still pending.</summary>
        private ServiceControllerStatus CurrentStatus
            => _stopPending && _status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending
                ? ServiceControllerStatus.StopPending
                : _status;

        /// <summary>
        /// Gets a value indicating whether the manager said what the status is. A sysvinit
        /// script without a 'status' action, or with one that doesn't say, leaves the status
        /// unknown. <see cref="Status"/> reports Stopped then, as the service wrapper does,
        /// and the cmdlets act on the service all the same.
        /// </summary>
        public bool StatusKnown { get; internal set; } = true;

        /// <summary>
        /// The process of a running launchd job as the manager lists it. It tells a job
        /// that is still going down from one the manager started again.
        /// </summary>
        internal int? ProcessId { get; set; }

        /// <summary>
        /// Gets the start type of the service, mapped onto the
        /// <see cref="ServiceStartMode"/> values also used on Windows. It is null for a
        /// service manager that doesn't report how a service is started, which launchd,
        /// sysvinit and OpenRC don't in what is asked of them.
        /// </summary>
        public ServiceStartMode? StartType { get; internal set; }

        /// <summary>Gets the description of the service when the manager provides one.</summary>
        public string? Description
        {
            get
            {
                LoadMissingDescription();
                return _description;
            }

            internal set
            {
                _description = value;
            }
        }

        private void LoadMissingDescription()
        {
            // A unit that was never loaded is listed without a description. It is looked up
            // for the whole catalog once, when a description is first read, so that
            // Get-Service reports the same display name for such a service however it was
            // found: by name, by display name, or in a listing.
            if (Volatile.Read(ref _description) is not null
                || ManagerKind != ServiceManagerKind.Systemd
                || _catalog is null)
            {
                return;
            }

            // The lookup fills in the services of the catalog, and only does anything the
            // first time. A controller that was copied from one of them, a dependency for
            // example, isn't one of them: it takes the result over, whenever it was copied.
            // The catalog is shared, and its descriptions are looked up once for all of it:
            // a reader that comes while the lookup is under way waits for it, instead of
            // taking the services for ones without a description.
            lock (_catalog)
            {
                if (_description is not null)
                {
                    return;
                }

                LoadMissingDescriptions(_catalog, OwnerToken);
                foreach (UnixServiceController service in _catalog.Services)
                {
                    if (string.Equals(service.Name, Name, StringComparison.Ordinal) && service._description is not null)
                    {
                        _description = service._description;
                        _displayName = service._displayName;
                        break;
                    }
                }
            }
        }

        /// <summary>Gets the sub state of a systemd service when available.</summary>
        public string? SubState { get; internal set; }

        /// <summary>Gets the unit file state of a systemd service when available.</summary>
        public string? UnitFileState { get; internal set; }

        /// <summary>Gets a value indicating whether the service can be stopped.</summary>
        public bool CanStop
        {
            get
            {
                Resolve();
                return _exists && CurrentStatus is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending;
            }
        }

        /// <summary>Gets a value indicating whether the service can be paused and continued. Always false on Unix.</summary>
        public bool CanPauseAndContinue => false;

        /// <summary>Gets the services that directly depend on this service (systemd only).</summary>
        public UnixServiceController[] DependentServices
        {
            get
            {
                // Each read would otherwise start a manager command and an enumeration.
                _dependentServices ??= GetRelatedServices(reverse: true);
                return _dependentServices;
            }
        }

        /// <summary>Gets the services this service directly depends on (systemd only).</summary>
        public UnixServiceController[] ServicesDependedOn
        {
            get
            {
                _servicesDependedOn ??= GetRelatedServices(reverse: false);
                return _servicesDependedOn;
            }
        }

        /// <summary>
        /// Gets the services this service depends on. Windows exposes this as an alias of
        /// <see cref="ServicesDependedOn"/> through type data, which doesn't apply to this type.
        /// </summary>
        public UnixServiceController[] RequiredServices => ServicesDependedOn;

        /// <summary>
        /// Enumerates all services known to the service manager.
        /// </summary>
        /// <returns>All services reported by the service manager, sorted by name.</returns>
        public static UnixServiceController[] GetServices()
        {
            return GetServices(ownerToken: null);
        }

        /// <summary>
        /// Enumerates all services known to the service manager on behalf of a running cmdlet
        /// invocation.
        /// </summary>
        /// <param name="ownerToken">The invocation token used to correlate the enumeration
        /// commands with the owning cmdlet run for cancellation.</param>
        /// <returns>All services reported by the service manager, sorted by name.</returns>
        internal static UnixServiceController[] GetServices(Guid? ownerToken)
        {
            return EnumerateServices(ownerToken, out _);
        }

        /// <summary>
        /// Removes the systemd unit suffix from a name pattern, so that '<c>ssh*.service</c>'
        /// matches the same services as '<c>ssh*</c>' and '<c>*.service</c>' as '<c>*</c>'.
        /// Service names don't carry the suffix, and neither do patterns for other managers.
        /// </summary>
        /// <param name="pattern">The name pattern to normalize.</param>
        /// <param name="usesUnitSuffix">Whether the manager that reported the services names
        /// its units with the suffix.</param>
        /// <returns>The pattern to match against service names.</returns>
        internal static string RemoveUnitSuffixFromPattern(string pattern, bool usesUnitSuffix)
        {
            // Only the manager that answered the enumeration decides this. Going by the
            // first manager on PATH would turn '*.service' into '*' on a system where an
            // idle systemd fell back to another manager, and stop every service.
            if (usesUnitSuffix && pattern.EndsWith(ServiceSuffix, StringComparison.OrdinalIgnoreCase))
            {
                return pattern[..^ServiceSuffix.Length];
            }

            return pattern;
        }

        /// <summary>
        /// Finds a service by the name a user gave for it in an enumerated catalog. Resolving
        /// each name through a new controller would enumerate the catalog again per name.
        /// </summary>
        /// <param name="serviceName">The name given for the service.</param>
        /// <param name="catalog">An enumeration of all services.</param>
        /// <param name="ownerToken">The token of the cmdlet invocation that looks the name up.</param>
        /// <returns>The service and whether it was found under a name other than the one given,
        /// which is its name without the unit suffix or in another case, or null when the
        /// catalog doesn't know the name.</returns>
        internal static (UnixServiceController? Service, bool ByOtherName) FindService(string serviceName, UnixServiceController[] catalog, Guid? ownerToken)
        {
            if (catalog.Length == 0)
            {
                return (null, false);
            }

            UnixServiceController? match = LookupName(serviceName.Trim(), catalog, catalog[0].ManagerKind, ownerToken, typedByUser: true, out bool byOtherName);
            if (match is not null)
            {
                match.OwnerToken = ownerToken;
            }

            return (match, byOtherName);
        }

        /// <summary>
        /// Lists the services of one manager, as the manager answers now.
        /// </summary>
        /// <param name="manager">The manager to list.</param>
        /// <param name="ownerToken">The invocation token used to correlate the enumeration
        /// command with the owning cmdlet run for cancellation.</param>
        /// <returns>All services the manager reports, sorted by name.</returns>
        internal static UnixServiceController[] ListServicesOf(ServiceManagerKind manager, Guid? ownerToken)
        {
            return EnumerateServices(ownerToken, manager, out _);
        }

        /// <summary>
        /// Tells whether a literal of -Include or -Exclude names a service, the way -Name
        /// resolves a name a user gave: by the name of the service, by that of its unit,
        /// through an alias, and only then by a differently cased name, which names one
        /// service, the first the manager lists so. So '-Exclude sshd' excludes 'ssh' when
        /// 'sshd.service' is an alias of it, and '-Include foo' includes one of 'FOO' and
        /// 'Foo': the one -Name gives.
        /// </summary>
        /// <remarks>
        /// The service is one the cmdlet brought up to date for its record. Its own name says
        /// where it can. What decides the rest is asked of the manager for the record, since a
        /// service can come into being, and a unit can go or be turned into an alias, while a
        /// pipeline runs. The listing is the costliest answer, so it is asked for last, where
        /// nothing else settles the literal.
        /// </remarks>
        /// <param name="name">The literal given for a name.</param>
        /// <param name="service">The service the literal is tested against, as its manager
        /// reports it for the record.</param>
        /// <param name="listing">The services of the service's manager as the manager lists
        /// them now.</param>
        /// <param name="queryUnit">Asks systemd about a unit by its full name, and returns
        /// what it said, or null when it knows no unit of that name.</param>
        /// <returns>Whether the literal names the service.</returns>
        internal static bool LiteralNames(string name, UnixServiceController service, Func<UnixServiceController[]> listing, Func<string, UnixServiceController?> queryUnit)
        {
            bool isSystemd = service.ManagerKind == ServiceManagerKind.Systemd;
            string bareName = isSystemd ? UnixServiceParser.RemoveServiceSuffix(name) : name;

            // The name of the service itself goes before all else.
            if (string.Equals(service.Name, name, StringComparison.Ordinal))
            {
                return true;
            }

            if (isSystemd)
            {
                if (!string.Equals(bareName, name, StringComparison.Ordinal))
                {
                    // The literal carries the unit suffix, so it can be the name of a service
                    // itself, as a unit can end in '.service' too: the service 'foo.service'
                    // has the unit 'foo.service.service'. The name of a service goes before
                    // that of the unit the literal reads as, as -Name puts it.
                    if (NamesServiceExactly(name, listing, queryUnit))
                    {
                        return false;
                    }

                    // The unit the literal reads as is this service's own: it isn't an alias
                    // then, as the service has that unit.
                    if (string.Equals(service.Name, bareName, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }

                // The unit the literal reads as, asked about for the record: an alias of this
                // service leads to it, and anything else names another service.
                if (queryUnit(UnitForTypedName(name)) is UnixServiceController unit)
                {
                    return string.Equals(service.Name, unit.Name, StringComparison.Ordinal);
                }
            }

            // Nothing is left that could name the service but a differently cased name.
            if (!string.Equals(service.Name, bareName, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // Which of the services of that case the literal names is for the listing to say,
            // as it is for -Name: the service of exactly that name, or else the first so named.
            UnixServiceController[] listed = listing();
            UnixServiceController? named = MatchExact(listed, name) ?? MatchIgnoreCase(listed, bareName);
            return string.Equals(service.Name, named?.Name, StringComparison.Ordinal);
        }

        /// <summary>
        /// Tells whether there is a service named exactly like a literal that carries the unit
        /// suffix, which goes before the service of the unit the literal reads as.
        /// </summary>
        /// <remarks>
        /// The unit of that name is asked about, and counts when it is a service of its own.
        /// When it isn't, it may still be one: an instance a template provided and that is
        /// listed. An instance the template could provide isn't, and isn't listed. So the
        /// listing decides then; where there's no listing, what was asked is left to stand.
        /// </remarks>
        private static bool NamesServiceExactly(string name, Func<UnixServiceController[]> listing, Func<string, UnixServiceController?> queryUnit)
        {
            if (queryUnit(name + ServiceSuffix) is not UnixServiceController own
                || !string.Equals(own.Name, name, StringComparison.Ordinal))
            {
                return false;
            }

            return own.IsUnitOfItsOwn || IsListed(name, listing);
        }

        private static bool IsListed(string name, Func<UnixServiceController[]> listing)
        {
            UnixServiceController[] listed;
            try
            {
                listed = listing();
            }
            catch (Win32Exception)
            {
                // The manager didn't answer the listing. What was asked of it stands.
                return false;
            }
            catch (InvalidOperationException e) when (e.Data.Contains("NoServiceManagerFound"))
            {
                return false;
            }

            return MatchExact(listed, name) is not null;
        }

        /// <summary>
        /// Loads the descriptions of the services of a catalog that were never loaded and
        /// therefore aren't listed with a description.
        /// </summary>
        /// <param name="catalog">The catalog to complete.</param>
        /// <param name="ownerToken">The invocation token used to correlate the query with the
        /// owning cmdlet run for cancellation.</param>
        private static void LoadMissingDescriptions(Catalog catalog, Guid? ownerToken)
        {
            // The descriptions of a catalog are looked up once. Those that stay without one,
            // because the unit has none or the query failed, would otherwise be asked for
            // again on every read.
            if (catalog.DescriptionsLoaded)
            {
                return;
            }

            // Set first: the getters that lead here must not come back while the
            // descriptions are being read.
            catalog.DescriptionsLoaded = true;

            List<UnixServiceController> pending = new();
            foreach (UnixServiceController service in catalog.Services)
            {
                if (service.ManagerKind == ServiceManagerKind.Systemd && service._description is null)
                {
                    pending.Add(service);
                }
            }

            if (pending.Count == 0)
            {
                return;
            }

            // One query for a batch of units keeps this at few manager commands for a
            // large catalog.
            const int batchSize = 50;
            var query = new UnixServiceController { OwnerToken = ownerToken };
            for (int start = 0; start < pending.Count; start += batchSize)
            {
                int count = Math.Min(batchSize, pending.Count - start);

                // '--' ends the options, so that a unit name can't be taken for one.
                string[] arguments = new string[count + 4];
                arguments[0] = "show";
                arguments[1] = "--property=Id,Description";
                arguments[2] = "--no-pager";
                arguments[3] = "--";
                for (int index = 0; index < count; index++)
                {
                    arguments[index + 4] = pending[start + index].UnitName();
                }

                string output;
                try
                {
                    output = query.RunQueryCommand("systemctl", arguments);
                }
                catch (Win32Exception)
                {
                    // Descriptions are best effort; matching by name still works.
                    return;
                }

                Dictionary<string, string> descriptions = UnixServiceParser.ParseSystemdUnitDescriptions(output);
                for (int index = 0; index < count; index++)
                {
                    UnixServiceController service = pending[start + index];
                    if (descriptions.TryGetValue(service.Name, out string? description) && description.Length > 0)
                    {
                        // The description is what tells a reader, without the lock, that the
                        // display name is there. So it's written last: a reader that sees it
                        // sees the name too.
                        service._displayName = description;
                        Volatile.Write(ref service._description, description);
                    }
                }
            }
        }

        /// <summary>
        /// Enumerates all services known to the service manager.
        /// </summary>
        /// <remarks>
        /// The managers found on PATH are tried in order of preference. A manager that is
        /// installed but doesn't answer is skipped in favor of the next one: 'systemctl' for
        /// example is present on systems that don't run systemd, such as some WSL
        /// distributions and containers, where the generic 'service' wrapper still works.
        /// When no manager answers, the failure of the preferred one is reported.
        /// </remarks>
        /// <param name="ownerToken">The invocation token used to correlate the enumeration
        /// commands with the owning cmdlet run for cancellation.</param>
        /// <param name="managerKind">The manager that answered.</param>
        /// <returns>All services reported by the service manager, sorted by name.</returns>
        internal static UnixServiceController[] EnumerateServices(Guid? ownerToken, out ServiceManagerKind managerKind)
        {
            return EnumerateServices(ownerToken, onlyManager: null, out managerKind);
        }

        /// <summary>
        /// Enumerates the services of one manager, or of the first one that answers.
        /// </summary>
        /// <param name="ownerToken">The invocation token used to correlate the enumeration
        /// commands with the owning cmdlet run for cancellation.</param>
        /// <param name="onlyManager">The one manager to ask, or null to ask the managers in
        /// order of preference until one answers.</param>
        /// <param name="managerKind">The manager that answered.</param>
        /// <param name="bound">What bounds the commands, when a wait for a status asks for
        /// them, or nothing.</param>
        /// <returns>All services reported by the service manager, sorted by name.</returns>
        private static UnixServiceController[] EnumerateServices(Guid? ownerToken, ServiceManagerKind? onlyManager, out ServiceManagerKind managerKind, CommandBound bound = default)
        {
            // Enumeration queries run on a transient instance carrying the caller's
            // invocation token, so cancellation reaches the manager commands, and the
            // bound of a wait, when it is one that asks.
            var query = new UnixServiceController { OwnerToken = ownerToken, _commandBound = bound };
            Win32Exception? preferredFailure = null;
            foreach ((string control, string status, ServiceManagerKind kind) in FindAvailableManagers())
            {
                if (onlyManager is ServiceManagerKind requested && requested != kind)
                {
                    continue;
                }

                List<UnixServiceController> services;
                try
                {
                    services = query.Enumerate(control, status, kind);
                }
                catch (Win32Exception e)
                {
                    preferredFailure ??= e;
                    continue;
                }

                services.Sort(static (x, y) => string.CompareOrdinal(x.Name, y.Name));
                UnixServiceController[] snapshot = services.ToArray();

                // The services share the catalog they came from: resolving a name or a
                // dependency against it doesn't need to enumerate the manager again.
                var catalog = new Catalog(snapshot);
                foreach (UnixServiceController service in snapshot)
                {
                    service.ManagerKind = kind;
                    service._catalog = catalog;
                    service.AttachDisplaySettings();
                }

                managerKind = kind;
                return snapshot;
            }

            if (preferredFailure is not null)
            {
                // Every installed manager failed; report the preferred one's failure.
                throw preferredFailure;
            }

            throw NewServiceManagerNotFoundException();
        }

        /// <summary>Starts the service.</summary>
        public void Start()
        {
            // The manager is asked for the state first: the service may be gone since, as one
            // is whose unit became an alias of another. Reading the status throws for a
            // service that doesn't exist, as Start does on Windows.
            StopWasQueued = false;
            AskStateBeforeActing();
            _ = Status;
            RunManagerOperation("start");
            _stopPending = false;
            _stopPendingProcessId = null;

            // The start commands return once the start job is done, and the job succeeded
            // when the command did: a oneshot unit can have completed, and be inactive
            // again, by now. The state the manager reports is read by Refresh().
            Status = ServiceControllerStatus.Running;
            StatusKnown = true;
            _statusAssumed = true;
        }

        /// <summary>Stops the service.</summary>
        public void Stop()
        {
            // The manager is asked for the state first: reading the status then throws for a
            // service that is gone. That comes first, also for a service of unknown status:
            // stopping one that is gone isn't to ask the manager, let alone for elevation.
            AskStateBeforeActing();
            _ = Status;

            // A sysvinit service that an enumeration shows as stopped may be one whose
            // status action is silent or doesn't say: the enumeration can't tell those from
            // a stopped service. So the action is asked before the stop is skipped.
            if (ManagerKind == ServiceManagerKind.SysVInit && !_statusFromAction && StatusKnown && Status is ServiceControllerStatus.Stopped)
            {
                Refresh();
            }

            // Stopping a service that is known to be inactive is a no-op, like the Windows
            // cmdlets, which ignore ERROR_SERVICE_NOT_ACTIVE. This also avoids launchd's
            // 'kill' failing with 'No such process' for a loaded job with no running process.
            // A service whose status the manager can't report is still stopped.
            if (!StatusKnown || Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending or ServiceControllerStatus.StopPending)
            {
                RunManagerOperation("stop");

                if (ManagerKind == ServiceManagerKind.LaunchD)
                {
                    // The stop commands of systemd, sysvinit and OpenRC return once the
                    // service has stopped. launchd's only asks the job to terminate: the
                    // stop is pending for as long as the manager still sees the same
                    // process, which is what a wait for the stopped state goes by.
                    _stopPending = true;
                    _stopPendingProcessId = ProcessId;
                    StopWithoutWaiting = false;
                    Refresh();
                    return;
                }

                if (ManagerKind == ServiceManagerKind.Systemd && StopWithoutWaiting)
                {
                    // The stop was only queued, by 'systemctl stop --no-block'. It's pending
                    // until the manager says otherwise, and nothing else is assumed of it.
                    Status = ServiceControllerStatus.StopPending;
                    StatusKnown = true;
                    _statusAssumed = true;
                    StopWasQueued = true;
                    StopWithoutWaiting = false;
                    return;
                }
            }

            // Nothing is queued, whether a stop was needed or not.
            _stopPending = false;
            _stopPendingProcessId = null;
            Status = ServiceControllerStatus.Stopped;
            StatusKnown = true;
            _statusAssumed = true;
        }

        /// <summary>
        /// Restarts the service through the service manager's native restart operation, which
        /// preserves the manager's dependency semantics (for example systemd's <c>PartOf=</c>).
        /// </summary>
        public void Restart()
        {
            StopWasQueued = false;
            AskStateBeforeActing();
            _ = Status;
            RunManagerOperation("restart");
            _stopPending = false;
            _stopPendingProcessId = null;
            Status = ServiceControllerStatus.Running;
            StatusKnown = true;
            _statusAssumed = true;
        }

        // Asks the manager for the state of the service before the controller acts on it,
        // unless it was asked for this controller for a pipeline record of an invocation
        // that's still going on, and nothing was changed through a controller since: that
        // state is as good as one asked for now. One asked for at another time isn't: the
        // service may have been started or stopped outside of PowerShell, or its unit may
        // have become an alias of another, which is to say that it's gone.
        private void AskStateBeforeActing()
        {
            bool askedForLiveRecord = _askedForRecord
                && OwnerToken is Guid invocation
                && s_liveInvocations.ContainsKey(invocation);
            _askedForRecord = false;
            if (!askedForLiveRecord || _stateAskedAt != Volatile.Read(ref s_mutations))
            {
                RefreshCore();
            }
        }

        /// <summary>Pausing a service is not supported on Unix.</summary>
        public void Pause()
        {
            throw new PlatformNotSupportedException(FormatMessage(ServiceResources.CouldNotSuspendServiceNotSupported, Name, DisplayName));
        }

        /// <summary>Resuming a paused service is not supported on Unix.</summary>
        public void Continue()
        {
            throw new PlatformNotSupportedException(FormatMessage(ServiceResources.CouldNotResumeServiceNotSupported, Name, DisplayName));
        }

        /// <summary>
        /// Waits for the service to reach the specified status or throws
        /// <see cref="System.TimeoutException"/> when the timeout expires. The timeout bounds
        /// the commands the wait asks the service manager for as well: one that hasn't
        /// answered when it expires is ended.
        /// </summary>
        /// <param name="desiredStatus">The status to wait for.</param>
        /// <param name="timeout">The maximum time to wait.</param>
        public void WaitForStatus(ServiceControllerStatus desiredStatus, TimeSpan timeout)
        {
            DateTime deadline = DateTime.UtcNow + timeout;

            // System.TimeoutException is what the shared cmdlet code catches on Unix.
            // System.ServiceProcess.TimeoutException can't be used here: constructing it
            // throws PlatformNotSupportedException on Unix.
            string timeoutMessage = string.Format(
                CultureInfo.CurrentCulture,
                "The service '{0}' did not reach the '{1}' status within the required timeout.",
                Name,
                desiredStatus);

            // Every command the wait asks the manager for has to have answered by the
            // deadline, so that an unresponsive one isn't waited for past the timeout.
            _commandBound = new CommandBound(deadline, null, timeoutMessage);
            bool cutOff = false;
            bool reached;
            try
            {
                reached = WaitUntil(desiredStatus, deadline);
            }
            catch (System.TimeoutException)
            {
                // A command of the wait didn't answer in time, and was ended.
                cutOff = true;
                reached = false;
            }
            finally
            {
                // The controller is left unresolved then, as after any query that didn't
                // complete: what is read of it next asks the manager again, as the cmdlets do
                // to tell how far the service got. That command is given the timeout of the
                // wait to answer, from its own start: a manager that is slow does answer in
                // it, and one that doesn't answer isn't waited for again.
                _commandBound = cutOff ? new CommandBound(null, timeout, timeoutMessage) : default;
            }

            if (!reached)
            {
                throw new System.TimeoutException(timeoutMessage);
            }
        }

        // How long a wait for a status pauses between two polls of the manager
        private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(200);

        private bool WaitUntil(ServiceControllerStatus desiredStatus, DateTime deadline)
        {
            // The status is only as good as the manager's last answer, so the manager is
            // asked first. The exception is the status assumed right after a command of
            // this controller, which the first wait after it goes by, for the state of a
            // start or stop. It's spent with that: a wait that follows asks the manager, as
            // the service may have changed state since, by other means than this controller.
            bool assumed = _statusAssumed;
            _statusAssumed = false;
            if (!assumed)
            {
                RefreshCore();
            }

            while (true)
            {
                if (Status == desiredStatus)
                {
                    return true;
                }

                // The pause between two polls is no longer than what's left of the time,
                // so that a short wait doesn't take a long one.
                TimeSpan left = deadline - DateTime.UtcNow;
                if (left <= TimeSpan.Zero)
                {
                    return false;
                }

                Thread.Sleep(left < PollInterval ? left : PollInterval);
                RefreshCore();
            }
        }

        /// <summary>Re-queries the service manager for the current service state.</summary>
        public void Refresh()
        {
            // A service that vanished while its stop was waited for is gone for good as far
            // as this refresh is concerned.
            _vanishedWhileStopping = false;
            RefreshCore();
        }

        private void RefreshCore()
        {
            _dependentServices = null;
            _servicesDependedOn = null;
            StopWasQueued = false;

            // The state isn't known until the manager has answered again. From here on the
            // controller is unresolved, so that a query that fails half-way leaves it that
            // way: a later read asks again instead of going by the state from before.
            _resolved = false;
            switch (ManagerKind)
            {
                case ServiceManagerKind.Systemd:
                    // A single-unit query is much cheaper than enumerating the whole catalog.
                    UnixServiceController? current = QueryUnit();
                    if (current is not null)
                    {
                        if (string.Equals(current.Name, Name, StringComparison.Ordinal))
                        {
                            CopyFrom(current);
                        }
                        else
                        {
                            // The unit doesn't exist as itself any longer: its name now leads
                            // to another one, as an alias does. The service of this controller
                            // is gone, and the other one isn't operated on in its place.
                            MarkGone();
                        }

                        return;
                    }

                    if (!_nameFromUser)
                    {
                        // The manager doesn't know the unit of a name it reported itself:
                        // the service is gone. The query settled that, so no enumeration is
                        // needed, which might not even answer.
                        MarkGone();
                        return;
                    }

                    break;

                case ServiceManagerKind.SysVInit:
                    // An enumeration runs the 'status' action of every installed init
                    // script; this runs the one of this service.
                    if (TryQuerySysVStatus())
                    {
                        // The status action ran, so the service is there, also if it had
                        // gone missing before.
                        _exists = true;
                        _resolved = true;
                        _stateAskedAt = Volatile.Read(ref s_mutations);
                        return;
                    }

                    break;
            }

            Resolve();
        }

        /// <summary>
        /// Marks the service as gone, as the manager said it is, and the controller as
        /// settled on that. A stop that was pending is over with it: nothing of the service
        /// is left to stop.
        /// </summary>
        private void MarkGone()
        {
            bool wasStopping = _stopPending;
            _exists = false;
            _resolved = true;
            _stopPending = false;
            _stopPendingProcessId = null;
            _statusAssumed = false;
            if (wasStopping)
            {
                // Kept over the refreshes of a wait for the stop: they find the stop no
                // longer pending, and the service is to count as stopped all the same.
                _status = ServiceControllerStatus.Stopped;
                StatusKnown = true;
                _vanishedWhileStopping = true;
            }
        }

        /// <summary>
        /// Queries the status of a SysV init script through its 'status' action, for this
        /// script alone, and reads the answer the way 'service --status-all' does.
        /// </summary>
        /// <returns>True when the status was determined, which includes an unknown one. False
        /// when only an enumeration can say whether the service still exists.</returns>
        private bool TryQuerySysVStatus()
        {
            string? control = FindCommandOnPath("service", GetPathDirectories());
            if (control is null)
            {
                return false;
            }

            RejectOptionLikeName(control);

            // Some init scripts write their status to standard error, and the wording of the
            // answer is read, so it must not depend on the locale of the user.
            ProcessStartInfo startInfo = CreateStartInfo(control, new[] { Name, "status" });
            UseEnglishMessages(startInfo);
            (string stdout, string stderr, int exitCode) = Execute(startInfo);
            string output = stdout + stderr;

            // The wrapper's answer for a service it doesn't know isn't a status. It is left
            // to the enumeration: only it can tell a service that is gone from one that is
            // stopped.
            if (output.Contains("unrecognized service", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            // The wrapper takes a script that answers with its usage for one of unknown
            // status, as it has no 'status' action. Otherwise LSB has the action tell by its
            // exit code: 0 when the service is running, and 1, 2 or 3 when it isn't, whether
            // it is dead with its pid file or lock file left behind or just not running.
            // The answer says so only when the action did say something: exit 0 with a word
            // is running, exit 1, 2 or 3 is stopped. Anything else doesn't say, whether the
            // action has no status to give, like the 4 of the LSB, or gives none, like one
            // that exits 0 without a word. A service of unknown status is one the cmdlets
            // act on all the same.
            bool answersWithUsage = output.Contains("usage:", StringComparison.OrdinalIgnoreCase);
            Status = ServiceControllerStatus.Stopped;
            if (!answersWithUsage && exitCode == 0 && output.Length > 0)
            {
                Status = ServiceControllerStatus.Running;
            }

            StatusKnown = !answersWithUsage && (exitCode is 1 or 2 or 3 || (exitCode == 0 && output.Length > 0));
            _statusFromAction = true;
            _statusAssumed = false;
            return true;
        }

        /// <summary>Releases resources used by the service controller.</summary>
        public void Dispose()
        {
        }

        /// <summary>Returns the service name.</summary>
        /// <returns>The service name.</returns>
        public override string ToString() => Name;

        /// <summary>
        /// Creates a controller for this service that belongs to the given cmdlet invocation
        /// and brings its state up to date.
        /// </summary>
        /// <remarks>
        /// The state is read for each record when it is processed: an enumeration taken at
        /// an earlier record can be outdated by then, for example in
        /// 'Get-Service a,b | Start-Service -PassThru | Stop-Service'. It costs a query for
        /// that service alone wherever the manager has one.
        /// </remarks>
        /// <param name="ownerToken">The token of the consuming cmdlet invocation.</param>
        /// <returns>A controller owned by the invocation.</returns>
        internal UnixServiceController CreateInvocationLocal(Guid ownerToken)
        {
            // Input objects carry the producer run's owner token; create an invocation-local
            // controller so refresh and mutation run under the consuming run's token and are
            // cancellable by it.
            var local = new UnixServiceController { OwnerToken = ownerToken };
            local.CopyStateFrom(this);
            local.Refresh();
            local._askedForRecord = true;
            local.AttachDisplaySettings();
            return local;
        }

        /// <summary>
        /// Registers a starting cmdlet invocation. Controllers created for it correlate their
        /// service manager commands with the invocation token until <see cref="EndInvocation"/>.
        /// </summary>
        /// <param name="ownerToken">The invocation token to register.</param>
        internal static void BeginInvocation(Guid ownerToken)
        {
            s_liveInvocations[ownerToken] = 0;
        }

        /// <summary>
        /// Kills the in-flight service manager command, if any. Called from the service
        /// cmdlets' <see cref="Cmdlet.StopProcessing"/> when the pipeline is stopped, so a
        /// hung init script or manager command can't keep the pipeline waiting. The
        /// cancellation persists for the invocation: a manager command launched later for
        /// the same owner token is terminated immediately.
        /// </summary>
        /// <param name="ownerToken">The invocation token whose commands to cancel.</param>
        internal static void CancelActiveCommand(Guid ownerToken)
        {
            CancellationTokenSource cts = s_cancellationSources.GetOrAdd(ownerToken, static _ => new CancellationTokenSource());
            cts.Cancel();
            if (s_activeProcesses.TryRemove(ownerToken, out Process? process))
            {
                TryKillProcess(process);
            }
        }

        /// <summary>
        /// Releases the state of a finished cmdlet invocation, once its records are
        /// processed, and once more when it is disposed, which the engine sees to even
        /// after a terminating error or a cancellation, where the records aren't processed
        /// to the end. Work performed afterwards through controllers that outlived the
        /// invocation is transient.
        /// </summary>
        /// <param name="ownerToken">The invocation token to clean up.</param>
        internal static void EndInvocation(Guid ownerToken)
        {
            s_liveInvocations.TryRemove(ownerToken, out _);
            if (s_cancellationSources.TryRemove(ownerToken, out CancellationTokenSource? cts))
            {
                cts.Dispose();
            }
        }

        private static string[] GetPathDirectories()
        {
            string pathVariable = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            return pathVariable.Split(':', StringSplitOptions.RemoveEmptyEntries);
        }

        private static IEnumerable<(string Control, string Status, ServiceManagerKind Kind)> FindAvailableManagers()
        {
            string[] pathDirectories = GetPathDirectories();
            foreach ((string control, string status, ServiceManagerKind kind) in ManagerCandidates)
            {
                if (FindCommandOnPath(control, pathDirectories) is not null
                    && FindCommandOnPath(status, pathDirectories) is not null)
                {
                    yield return (control, status, kind);
                }
            }
        }

        private static void TryKillProcess(Process process)
        {
            try
            {
                // Kill the whole tree so the sudo wrapper and init scripts are terminated too.
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // The process has not started or already exited.
            }
            catch (Win32Exception)
            {
                // The process could not be killed, for example because it already exited.
            }
            catch (AggregateException)
            {
                // The process tree was only partially terminated, for example because an
                // elevated descendant survived. The waits are cancelled independently of it.
            }
        }

        private static void ObserveRead(Task? task)
        {
            if (task is null || task.IsCompleted)
            {
                return;
            }

            // Never block on a read that may still be waiting for a pipe the process tree
            // left open; just make sure a late failure doesn't surface as unobserved.
            _ = task.ContinueWith(
                static completed => _ = completed.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default);
        }

        private static async Task ReadIntoAsync(StreamReader reader, StringBuilder destination, CancellationToken cancellationToken)
        {
            // The output is collected incrementally, so whatever arrived is kept even when
            // the rest of the stream is abandoned. A reader can outlive the drain, so
            // appends and the final copy share the builder as their lock.
            char[] buffer = new char[4096];
            while (true)
            {
                int read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return;
                }

                lock (destination)
                {
                    destination.Append(buffer, 0, read);
                }
            }
        }

        private static string Snapshot(StringBuilder builder)
        {
            lock (builder)
            {
                return builder.ToString();
            }
        }

        private static string? FindCommandOnPath(string command, string[] pathDirectories)
        {
            foreach (string directory in pathDirectories)
            {
                string candidate = Path.Combine(directory, command);
                if (File.Exists(candidate) && IsExecutable(candidate))
                {
                    return candidate;
                }
            }

            return null;
        }

        private static bool IsExecutable(string path)
        {
            // access(X_OK) checks whether the current user can actually execute the file,
            // honoring ownership and group permissions; a mere execute bit on a file owned
            // by another user would let discovery select an unusable command.
            return UnixServiceNativeMethods.CanExecute(path);
        }

        // The diagnostics of sudo that say the command was not run for lack of
        // authentication. sudo prints them through its warning function, and sudo-rs, the
        // Rust implementation that some distributions ship as sudo, through its own, both
        // with the program name as the prefix. sudo is started with an English locale, so
        // their wording is fixed.
        private static readonly string[] SudoAuthenticationFailures =
        {
            "password is required",
            "incorrect password",
            "must have a tty",
            "no tty present",
            "a terminal is required",
            "interactive authentication is required",
            "I'm afraid I can't do that",
            "incorrect authentication attempts",
        };

        // The refusals of the sudoers policy. The plugin of sudo prints them without the
        // prefix, so they are recognized by their whole format: the output of the command
        // shares the stream, and a line that merely contains similar words isn't one of
        // sudo's. sudo-rs prints its own with the prefix, which is left off first.
        private static readonly Regex[] SudoersDenials =
        {
            // Sorry, user bob is not allowed to execute 'systemctl stop sshd.service' as root on host.
            new(@"^Sorry, user \S+ is not allowed to execute '.+' as \S+ on \S+\.", RegexOptions.CultureInvariant),

            // Sorry, user bob may not run sudo on host.
            // Sorry, user bob may not run /usr/bin/systemctl stop sshd.service on host.
            new(@"^Sorry, user \S+ may not run .+ on \S+\.", RegexOptions.CultureInvariant),

            // bob is not in the sudoers file. Older versions add: This incident will be reported.
            new(@"^\S+ is not in the sudoers file\.", RegexOptions.CultureInvariant),

            // bob is not allowed to run sudo on host.
            new(@"^\S+ is not allowed to run sudo on \S+\.", RegexOptions.CultureInvariant),
        };

        // What sudo-rs says when it can't find the user. It always prints with the prefix,
        // and the words alone aren't sudo's: an init script can report a user of its own
        // that isn't found.
        private static readonly Regex[] SudoPrefixedDenials =
        {
            // sudo: user 'bob' not found
            new(@"^user '.+' not found$", RegexOptions.CultureInvariant),
        };

        private static bool HasSudoAuthorizationFailure(string stderr)
        {
            // Only an authorization failure means that elevation is unavailable. A warning,
            // such as a host name that can't be resolved, is followed by the command running
            // as usual: what the command then reported is the failure.
            foreach (string rawLine in stderr.Split('\n'))
            {
                string line = rawLine.TrimStart();
                bool isSudoDiagnostic = line.StartsWith(SudoDiagnosticPrefix, StringComparison.Ordinal);
                string message = isSudoDiagnostic ? line[SudoDiagnosticPrefix.Length..].TrimStart() : line;

                // The words alone are only sudo's when the line is its: a command can say
                // that a password is required as well.
                if (isSudoDiagnostic)
                {
                    foreach (string phrase in SudoAuthenticationFailures)
                    {
                        if (message.Contains(phrase, StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }

                    foreach (Regex denial in SudoPrefixedDenials)
                    {
                        if (denial.IsMatch(message))
                        {
                            return true;
                        }
                    }
                }

                foreach (Regex denial in SudoersDenials)
                {
                    if (denial.IsMatch(message))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static ProcessStartInfo CreateStartInfo(string fileName, string[] arguments)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };

            // systemd colors what it prints, and puts links into it, when the environment
            // says so, also into a pipe. What it prints is read here, not looked at.
            startInfo.Environment["SYSTEMD_COLORS"] = "0";
            startInfo.Environment["SYSTEMD_URLIFY"] = "0";
            foreach (string argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            return startInfo;
        }

        private static InvalidOperationException NewServiceManagerNotFoundException()
        {
            var exception = new InvalidOperationException(ServiceResources.ServiceManagerNotFound);
            exception.Data["NoServiceManagerFound"] = true;
            return exception;
        }

        private static string FormatMessage(string resourceId, params object[] args)
        {
            return string.Format(CultureInfo.CurrentCulture, resourceId, args);
        }

        private (string Stdout, string Stderr, int ExitCode) Execute(ProcessStartInfo startInfo)
        {
            // A command can be bound. One a wait for a status asks for has to have answered
            // when the wait times out, so that an unresponsive manager isn't waited for past
            // that: the process is killed when the moment passes. A moment that passed before
            // the command is spent on it, and the command isn't started. The time a command is
            // given is for that command alone.
            CommandBound bound = _commandBound;
            if (bound.Time is not null)
            {
                _commandBound = default;
            }

            DateTime? deadline = bound.DeadlineAt(DateTime.UtcNow);
            if (deadline is DateTime passed && passed <= DateTime.UtcNow)
            {
                throw new System.TimeoutException(bound.Message);
            }

            // Only a live cmdlet invocation owns persistent cancellation state. Controllers
            // that outlived their invocation (for example saved Get-Service output) run as
            // transient work with an isolated key that is released right after the command.
            bool isLiveInvocation = OwnerToken.HasValue && s_liveInvocations.ContainsKey(OwnerToken.Value);
            Guid executionKey = isLiveInvocation ? OwnerToken!.Value : Guid.NewGuid();
            CancellationTokenSource cts = s_cancellationSources.GetOrAdd(executionKey, static _ => new CancellationTokenSource());
            if (cts.IsCancellationRequested)
            {
                // The pipeline was stopped before this command could launch.
                throw new OperationCanceledException(cts.Token);
            }

            StringBuilder stdout = new();
            StringBuilder stderr = new();
            Task? stdoutTask = null;
            Task? stderrTask = null;
            using CancellationTokenSource drain = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
            using CancellationTokenSource exitWait = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
            using Process process = new() { StartInfo = startInfo };
            s_activeProcesses[executionKey] = process;
            bool cutOff = false;
            Timer? deadlineTimer = null;
            try
            {
                process.Start();

                // The timer starts with the process, so that it can't pass before there is
                // one to kill. What's left of the time is its due time, and no less than none.
                // The wait for the process to end doesn't depend on the kill succeeding: a
                // process that can't be killed isn't waited for past the deadline either.
                if (deadline is DateTime limit)
                {
                    TimeSpan remaining = limit - DateTime.UtcNow;
                    deadlineTimer = new Timer(
                        _ =>
                        {
                            Volatile.Write(ref cutOff, true);
                            try
                            {
                                exitWait.Cancel();
                                TryKillProcess(process);
                            }
                            catch (ObjectDisposedException)
                            {
                                // The command ended and its cleanup ran while the timer was
                                // on its way here: there's nothing left to end.
                            }
                        },
                        null,
                        remaining < TimeSpan.Zero ? TimeSpan.Zero : remaining,
                        Timeout.InfiniteTimeSpan);
                }

                // Best-effort termination on cancellation. Elevated descendants may survive
                // the kill, so the waits below are cancelled independently of it.
                using CancellationTokenRegistration registration = cts.Token.Register(
                    static state => TryKillProcess((Process)state!),
                    process);

                // Drain both streams concurrently: reading them sequentially can deadlock
                // on a full pipe.
                stdoutTask = ReadIntoAsync(process.StandardOutput, stdout, drain.Token);
                stderrTask = ReadIntoAsync(process.StandardError, stderr, drain.Token);
                process.WaitForExitAsync(exitWait.Token).GetAwaiter().GetResult();
                if (Volatile.Read(ref cutOff))
                {
                    drain.Cancel();
                    ObserveRead(stdoutTask);
                    ObserveRead(stderrTask);
                    throw new System.TimeoutException(bound.Message);
                }

                // The manager exited. A daemon it started can inherit the pipes and keep
                // them open, so the remaining drain is bounded and whatever was received
                // so far is used. The bound is what's left of the deadline, when there is
                // one: the command has to have answered by then, whatever holds its pipes.
                TimeSpan drainLimit = StreamDrainTimeout;
                if (deadline is DateTime until)
                {
                    TimeSpan left = until - DateTime.UtcNow;
                    if (left < drainLimit)
                    {
                        drainLimit = left < TimeSpan.Zero ? TimeSpan.Zero : left;
                    }
                }

                try
                {
                    if (!Task.WhenAll(stdoutTask, stderrTask).Wait(drainLimit))
                    {
                        // Stop the readers as soon as they return from the pipe they may
                        // still be blocked on.
                        drain.Cancel();
                        ObserveRead(stdoutTask);
                        ObserveRead(stderrTask);
                    }
                }
                catch (AggregateException)
                {
                    // A stream failed after the manager exited; its output so far is kept.
                }

                if (Volatile.Read(ref cutOff))
                {
                    ObserveRead(stdoutTask);
                    ObserveRead(stderrTask);
                    throw new System.TimeoutException(bound.Message);
                }

                // The readers append under the same lock, so one that hasn't stopped yet
                // can't change the output while it is copied.
                return (Snapshot(stdout), Snapshot(stderr), process.ExitCode);
            }
            catch (OperationCanceledException)
            {
                ObserveRead(stdoutTask);
                ObserveRead(stderrTask);
                if (Volatile.Read(ref cutOff))
                {
                    // The wait for the process was ended by the deadline, not by a stop of
                    // the pipeline.
                    throw new System.TimeoutException(bound.Message);
                }

                throw;
            }
            finally
            {
                if (deadlineTimer is not null)
                {
                    // A callback that's under way is waited for, so that it can't come at
                    // the cancellation source or the process once they're disposed of.
                    using ManualResetEvent callbackDone = new(false);
                    deadlineTimer.Dispose(callbackDone);
                    callbackDone.WaitOne();
                }

                s_activeProcesses.TryRemove(executionKey, out _);
                if (!isLiveInvocation && s_cancellationSources.TryRemove(executionKey, out CancellationTokenSource? transientSource))
                {
                    transientSource.Dispose();
                }
            }
        }

        private string RunQueryCommand(string command, string[] arguments, bool mergeErrorStream = false, bool englishMessages = false)
        {
            string? commandPath = FindCommandOnPath(command, GetPathDirectories());
            if (commandPath is null)
            {
                throw NewServiceManagerNotFoundException();
            }

            ProcessStartInfo startInfo = CreateStartInfo(commandPath, arguments);
            if (englishMessages)
            {
                UseEnglishMessages(startInfo);
            }

            (string stdout, string stderr, int exitCode) = Execute(startInfo);
            if (exitCode != 0)
            {
                ThrowManagerFailure(exitCode, stderr, stdout);
            }

            return mergeErrorStream ? stdout + stderr : stdout;
        }

        // Where the service wrapper finds the scripts of sysvinit, which are its services
        private static readonly string[] InitScriptDirectories = { "/etc/rc.d/init.d", "/etc/init.d" };

        /// <summary>
        /// Lists the scripts of sysvinit: the executable files of the directory the service
        /// wrapper runs them from.
        /// </summary>
        /// <returns>The names of the scripts, sorted, or none when there's no such directory.</returns>
        private static List<string> ListInitScripts()
        {
            foreach (string directory in InitScriptDirectories)
            {
                List<string> scripts = new();
                try
                {
                    if (!Directory.Exists(directory))
                    {
                        continue;
                    }

                    foreach (string path in Directory.EnumerateFiles(directory))
                    {
                        if ((File.GetUnixFileMode(path) & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0)
                        {
                            scripts.Add(Path.GetFileName(path));
                        }
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // Not to be read: no scripts are known from here.
                    continue;
                }

                scripts.Sort(StringComparer.Ordinal);
                return scripts;
            }

            return new();
        }

        /// <summary>
        /// The services of sysvinit as far as a listing can tell: one for each script, with
        /// the state the script's status action said, where it said something understood
        /// about a service of the script's own name. A script that said nothing the wrapper
        /// lists, or nothing understood, is of unknown status.
        /// </summary>
        private static List<UnixServiceController> ListInitScriptServices(List<UnixServiceController> said, List<string> scripts)
        {
            var byName = new Dictionary<string, UnixServiceController>(said.Count, StringComparer.Ordinal);
            foreach (UnixServiceController service in said)
            {
                byName.TryAdd(service.Name, service);
            }

            var services = new List<UnixServiceController>(scripts.Count);
            foreach (string script in scripts)
            {
                services.Add(byName.TryGetValue(script, out UnixServiceController? service)
                    ? service
                    : new UnixServiceController
                    {
                        Name = script,
                        DisplayName = script,
                        Status = ServiceControllerStatus.Stopped,
                        StatusKnown = false,
                    });
            }

            return services;
        }

        private List<UnixServiceController> Enumerate(string control, string status, ServiceManagerKind kind)
        {
            switch (kind)
            {
                case ServiceManagerKind.Systemd:
                    {
                        // --plain keeps failed units from being prefixed with a marker,
                        // so their rows still start with the unit name.
                        string units = RunQueryCommand(control, new[] { "list-units", "--type=service", "--all", "--plain", "--no-legend", "--no-pager" });
                        string unitFiles = RunQueryCommand(control, new[] { "list-unit-files", "--type=service", "--no-legend", "--no-pager" });
                        List<UnixServiceController> services = UnixServiceParser.ParseSystemdListUnits(units);
                        UnixServiceParser.MergeSystemdUnitFiles(services, unitFiles);
                        return services;
                    }

                case ServiceManagerKind.LaunchD:
                    {
                        // 'launchctl list' reports the jobs of the caller's own domain.
                        return UnixServiceParser.ParseLaunchCtlList(RunQueryCommand(status, new[] { "list" }));
                    }

                case ServiceManagerKind.SysVInit:
                    {
                        // Some init scripts write their status to standard error, and what
                        // they say is read, so it has to be English.
                        string output = RunQueryCommand(status, new[] { "--status-all" }, mergeErrorStream: true, englishMessages: true);
                        List<UnixServiceController> services = UnixServiceParser.ParseSysVStatusAll(output, out bool wrapperListsServices);
                        if (!wrapperListsServices)
                        {
                            // Red Hat's wrapper passes on what the status action of each
                            // script said, and a script calls its service what it likes. The
                            // scripts are the services, each under the name of its file.
                            List<string> scripts = ListInitScripts();
                            if (scripts.Count > 0)
                            {
                                services = ListInitScriptServices(services, scripts);
                            }
                            else if (services.Count == 0 && !string.IsNullOrWhiteSpace(output))
                            {
                                // No scripts to go by, and the wrapper said something, but in
                                // no way that's understood. That isn't a listing without
                                // services.
                                throw new Win32Exception(
                                    string.Format(CultureInfo.CurrentCulture, "The listing of the services isn't understood: {0}", output.Trim()));
                            }
                        }

                        return services;
                    }

                case ServiceManagerKind.OpenRC:
                    {
                        List<UnixServiceController> services = UnixServiceParser.ParseOpenRcStatusAll(RunQueryCommand(status, new[] { "--all" }));

                        // 'rc-status' only reports services in a runlevel or started dynamically;
                        // add the installed services that belong to no runlevel as stopped.
                        UnixServiceParser.MergeOpenRcInstalledServices(services, RunQueryCommand(control, new[] { "--list" }));
                        return services;
                    }

                default:
                    return new List<UnixServiceController>();
            }
        }

        private string UnitName() => Name + ServiceSuffix;

        private UnixServiceController? QueryUnit()
        {
            // The name of this controller is the one the manager reported, without its unit
            // suffix, so the unit is always the name with the suffix appended. A unit can
            // itself end in '.service', like 'foo.service.service', whose name is
            // 'foo.service': that must not be taken for the unit 'foo.service'.
            return QueryUnit(UnitName(), OwnerToken, TakeBound());
        }

        internal static UnixServiceController? QueryUnit(string unit, Guid? ownerToken)
        {
            return QueryUnit(unit, ownerToken, bound: default);
        }

        private static UnixServiceController? QueryUnit(string unit, Guid? ownerToken, CommandBound bound)
        {
            // A template, 'getty@.service', isn't a unit the manager knows: its instances
            // are. Asked about one, systemctl fails rather than reports a load state, so
            // nothing is asked. The listing leaves templates out for the same reason.
            if (unit.EndsWith("@" + ServiceSuffix, StringComparison.Ordinal))
            {
                return null;
            }

            // The properties are requested in 'key=value' form and read by key: systemctl
            // doesn't preserve the order of the requested properties. '--' ends the options,
            // so that a unit name can't be taken for one.
            string? control = FindCommandOnPath("systemctl", GetPathDirectories());
            if (control is null)
            {
                throw NewServiceManagerNotFoundException();
            }

            var query = new UnixServiceController { OwnerToken = ownerToken, _commandBound = bound };
            (string stdout, string stderr, int exitCode) = query.Execute(
                CreateStartInfo(control, new[] { "show", "--property=LoadState,Id,ActiveState,SubState,Description,UnitFileState", "--no-pager", "--", unit }));

            // A unit the manager doesn't know is reported with that load state. An answer
            // without one isn't an answer: the manager isn't running, or didn't let the user
            // ask. That isn't a missing unit. Taken for one, a lookup would go on to a
            // differently cased service, and have a cmdlet operate on that one.
            UnixServiceController? service = UnixServiceParser.CreateFromSystemdUnitProperties(stdout);
            if (service is null && !stdout.Contains("LoadState=", StringComparison.Ordinal))
            {
                ThrowManagerFailure(exitCode, stderr, stdout);
            }

            // A unit that isn't listed, like an instance of a template, is known through
            // this query only. It is to look like the services of the enumeration.
            service?.AttachDisplaySettings();
            return service;
        }

        private static string UnitForTypedName(string name)
        {
            // A name typed by a user may or may not carry the unit suffix.
            return name.EndsWith(ServiceSuffix, StringComparison.OrdinalIgnoreCase)
                ? name
                : name + ServiceSuffix;
        }

        private string QueryLaunchDomain()
        {
            // 'launchctl list' is a legacy subcommand, and those pick their domain by
            // whether they run as root: as root they list the system domain, whatever
            // session root's shell was started in. 'sudo pwsh' from a desktop session
            // inherits that session, which 'managername' would report, so it isn't asked.
            if (UnixServiceNativeMethods.GetEffectiveUserId() == 0)
            {
                return SystemLaunchDomain;
            }

            // For anyone else, 'launchctl managername' reports the bootstrap domain of the
            // caller, which the jobs of 'launchctl list' belong to. It can't be derived
            // from the UID alone: a GUI session ('Aqua') runs in 'gui/<uid>', an SSH or
            // background session ('StandardIO', 'Background') in the per-user domain
            // 'user/<uid>'.
            // The query runs through this controller so that a pipeline stop can cancel it.
            string uid = UnixServiceNativeMethods.GetUserId().ToString(CultureInfo.InvariantCulture);
            string fallback = $"gui/{uid}";
            string managerName;
            try
            {
                managerName = RunQueryCommand("launchctl", new[] { "managername" }).Trim();
            }
            catch (Win32Exception)
            {
                return fallback;
            }

            return managerName.ToUpperInvariant() switch
            {
                "SYSTEM" => SystemLaunchDomain,
                "AQUA" => $"gui/{uid}",
                "STANDARDIO" or "BACKGROUND" => $"user/{uid}",
                _ => fallback,
            };
        }

        private static string[] LaunchArguments(string action, string target)
        {
            return action switch
            {
                "start" => new[] { "kickstart", target },
                "stop" => new[] { "kill", "SIGTERM", target },
                _ => new[] { "kickstart", "-k", target },
            };
        }

        private void RunManagerOperation(string action)
        {
            string control;
            string[] arguments;
            switch (ManagerKind)
            {
                case ServiceManagerKind.Systemd:
                    control = "systemctl";

                    // '--no-ask-password' keeps systemd from bringing up an authentication
                    // prompt, and '--' ends the options, so that a unit name can't be taken
                    // for one. systemd may authorize a user on its own, for example through
                    // a polkit rule, so the command is tried without elevation first.
                    // '--no-block' has a stop only queued, for a caller that doesn't wait.
                    arguments = action == "stop" && StopWithoutWaiting
                        ? new[] { action, "--no-ask-password", "--no-block", "--", UnitName() }
                        : new[] { action, "--no-ask-password", "--", UnitName() };
                    RunControlCommand(control, arguments, canRunUnelevated: true, canElevate: true);
                    return;

                case ServiceManagerKind.LaunchD:
                    {
                        control = "launchctl";
                        string domain = QueryLaunchDomain();

                        // Jobs in the caller's own domain are managed without elevation, and
                        // only the system domain is elevated to.
                        bool isSystemDomain = domain == SystemLaunchDomain;
                        RunControlCommand(
                            control,
                            LaunchArguments(action, domain + "/" + Name),
                            canRunUnelevated: !isSystemDomain,
                            canElevate: isSystemDomain);
                        return;
                    }

                case ServiceManagerKind.OpenRC:
                    control = "rc-service";
                    break;

                default:
                    control = "service";
                    break;
            }

            RejectOptionLikeName(control);
            RunControlCommand(control, new[] { Name, action }, canRunUnelevated: false, canElevate: true);
        }

        // The service wrapper and rc-service take the name of the script before the action.
        // One that starts with a dash they read as an option of their own: 'service
        // --status-all stop' lists the services and reports success. They have no way of
        // ending their options, so such a name isn't passed on.
        private void RejectOptionLikeName(string control)
        {
            if (Name.StartsWith('-'))
            {
                throw new InvalidOperationException(
                    string.Format(CultureInfo.CurrentCulture, "The service name '{0}' would be read as an option of '{1}'.", Name, control));
            }
        }

        /// <summary>
        /// Runs a command that changes a service.
        /// </summary>
        /// <param name="control">The command of the service manager.</param>
        /// <param name="arguments">The arguments for the command.</param>
        /// <param name="canRunUnelevated">Whether the manager may let a user who isn't root
        /// run the command, so that it is tried without elevation first. When the manager
        /// denies it, the command is run again with elevation.</param>
        /// <param name="canElevate">Whether elevation through sudo can make the command
        /// succeed for a user who isn't root.</param>
        private void RunControlCommand(string control, string[] arguments, bool canRunUnelevated, bool canElevate)
        {
            string? commandPath = FindCommandOnPath(control, GetPathDirectories());
            if (commandPath is null)
            {
                throw NewServiceManagerNotFoundException();
            }

            bool isRoot = UnixServiceNativeMethods.GetEffectiveUserId() == 0;
            if (isRoot || canRunUnelevated)
            {
                ProcessStartInfo startInfo = CreateStartInfo(commandPath, arguments);
                if (!isRoot && canElevate)
                {
                    // Whether the command is run again through sudo depends on the wording
                    // of its failure, so that must not depend on the locale of the user.
                    UseEnglishMessages(startInfo);
                }

                (string stdout, string stderr, int exitCode) = Execute(startInfo);
                if (exitCode == 0)
                {
                    NoteServiceChanged();
                    return;
                }

                // This was the only attempt for root, and for a command that can't be
                // elevated. It is also the last one when the command ran with the rights of
                // the user and the manager let it: running it again as root can only help
                // when the manager denied it to the user. A command that was allowed to run
                // and failed has already done what it does, and must not do it twice.
                if (isRoot || !canElevate || !IsDeniedToUser(stderr))
                {
                    ThrowManagerFailure(exitCode, stderr, stdout);
                }
            }

            // The command needs elevation from the start, or was denied to the user: it is
            // run again through 'sudo -n', which never prompts for a password.
            string? sudoPath = FindCommandOnPath("sudo", GetPathDirectories());
            if (sudoPath is null)
            {
                throw NewSudoRequiredException();
            }

            string[] sudoArguments = new string[arguments.Length + 2];
            sudoArguments[0] = "-n";

            // The manager goes by its name, not by the path found on the PATH of the
            // caller: sudo looks the command up as its configuration says, with secure_path,
            // so a sudoers rule that names the manager matches, and the command that runs
            // as root isn't one planted in a directory of the caller's PATH.
            sudoArguments[1] = control;
            arguments.CopyTo(sudoArguments, 2);
            ProcessStartInfo elevatedStartInfo = CreateStartInfo(sudoPath, sudoArguments);

            // sudo's own diagnostics are recognized by their wording as well.
            UseEnglishMessages(elevatedStartInfo);

            (string elevatedStdout, string elevatedStderr, int elevatedExitCode) = Execute(elevatedStartInfo);
            if (elevatedExitCode != 0)
            {
                if (HasSudoAuthorizationFailure(elevatedStderr))
                {
                    throw NewSudoRequiredException();
                }

                ThrowManagerFailure(elevatedExitCode, elevatedStderr, elevatedStdout);
            }

            NoteServiceChanged();
        }

        // Notes that a command changed a service through a controller, so that controllers ask
        // the manager again before they go by a state they were told before.
        private static void NoteServiceChanged()
        {
            Interlocked.Increment(ref s_mutations);
        }

        // What a failed command reported. Init scripts often write what went wrong to
        // standard output only, and a warning of sudo can share standard error with the
        // real failure: what both streams have is kept when both have something.
        private static string FailureDetail(string stderr, string stdout)
        {
            string errors = stderr.Trim();
            string output = stdout.Trim();
            if (errors.Length == 0)
            {
                return stdout;
            }

            if (output.Length == 0)
            {
                return stderr;
            }

            return errors + Environment.NewLine + output;
        }

        // The wording of a command's messages is read, so the messages must not depend on
        // the locale of the user. Only the messages are fixed. An init script hands its
        // environment on to the daemon it starts, whose encoding and collation are to stay
        // what the user's are.
        private static void UseEnglishMessages(ProcessStartInfo startInfo)
        {
            // LC_ALL stands in for every category at once. Leaving it off would change all
            // the others to what LANG or each LC_* says, so each category gets from it what
            // it stood in for. Then LC_MESSAGES is the only one that's fixed. gettext goes by
            // LANGUAGE before anything else, so that one is left off.
            if (startInfo.Environment.TryGetValue("LC_ALL", out string? all) && !string.IsNullOrEmpty(all))
            {
                foreach (string category in NonMessageLocaleCategories)
                {
                    startInfo.Environment[category] = all;
                }
            }

            startInfo.Environment.Remove("LC_ALL");
            startInfo.Environment.Remove("LANGUAGE");
            startInfo.Environment["LC_MESSAGES"] = "C";
        }

        private static readonly string[] NonMessageLocaleCategories =
        {
            "LC_CTYPE", "LC_COLLATE", "LC_MONETARY", "LC_NUMERIC", "LC_TIME", "LC_ADDRESS",
            "LC_IDENTIFICATION", "LC_MEASUREMENT", "LC_NAME", "LC_PAPER", "LC_TELEPHONE",
        };

        // How systemctl ends the line 'Failed to <verb> <unit>: ...' when it refused to run
        // the command for the user who asked for it. What it says depends on the version and
        // on whether polkit asked for authentication, refused, or isn't installed at all.
        private static readonly string[] SystemctlDenials =
        {
            "Access denied",
            "Interactive authentication required",
            "Permission denied",
        };

        private static bool IsDeniedToUser(string stderr)
        {
            // The command ran with a fixed English locale, so its wording is known. The
            // reason must start the line's message: a failure of the unit itself can say
            // 'Permission denied' further on, like one whose program can't be executed.
            foreach (string rawLine in stderr.Split('\n'))
            {
                string line = rawLine.TrimStart();
                if (!line.StartsWith("Failed to ", StringComparison.Ordinal))
                {
                    continue;
                }

                int reasonStart = line.IndexOf(": ", StringComparison.Ordinal);
                if (reasonStart < 0)
                {
                    continue;
                }

                string reason = line[(reasonStart + 2)..];
                foreach (string denial in SystemctlDenials)
                {
                    if (reason.StartsWith(denial, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static void ThrowManagerFailure(int exitCode, string stderr, string stdout)
        {
            string detail = FailureDetail(stderr, stdout).TrimEnd();
            throw new Win32Exception(
                exitCode,
                detail.Length > 0 ? detail : FormatMessage(ServiceResources.ExitCodeWithoutStderr, exitCode));
        }

        private InvalidOperationException NewSudoRequiredException()
        {
            var exception = new InvalidOperationException(
                FormatMessage(ServiceResources.SudoRequired, Name, DisplayName));
            exception.Data["SudoRequired"] = true;
            return exception;
        }

        private UnixServiceController[] GetRelatedServices(bool reverse)
        {
            Resolve();
            if (!_exists || ManagerKind != ServiceManagerKind.Systemd)
            {
                return Array.Empty<UnixServiceController>();
            }

            // Query the direct dependency properties instead of 'list-dependencies', which
            // recursively expands target units and would pull in transitive dependencies.
            // '--' ends the options, so that a unit name can't be taken for one.
            string[] arguments = reverse
                ? new[] { "show", "--property=WantedBy,RequiredBy", "--value", "--no-pager", "--", UnitName() }
                : new[] { "show", "--property=Wants,Requires", "--value", "--no-pager", "--", UnitName() };
            string output = RunQueryCommand("systemctl", arguments);
            List<string> dependencyNames = UnixServiceParser.ParseSystemdDependencyUnits(output);
            if (dependencyNames.Count == 0)
            {
                return Array.Empty<UnixServiceController>();
            }

            // Resolve the dependencies against a single enumeration instead of
            // re-enumerating the whole catalog for every dependency: the one this service
            // came from, so that reading the properties of many services doesn't enumerate
            // once per service. The invocation token is carried along so that an
            // enumeration that is still needed stays cancellable. That enumeration asks the
            // manager of this service only, so that a dependency is never taken from another
            // manager's service of the same name.
            UnixServiceController[] services = _catalog?.Services ?? EnumerateServices(OwnerToken, ManagerKind, out _);
            List<UnixServiceController> result = new();
            foreach (string dependencyName in dependencyNames)
            {
                // Systemd unit names are case-sensitive: exclude only the service itself, and
                // match the native names exactly so that a missing 'foo.service' isn't
                // resolved to a distinct 'FOO.service'.
                if (string.Equals(dependencyName, Name, StringComparison.Ordinal))
                {
                    continue;
                }

                UnixServiceController? match = null;
                foreach (UnixServiceController candidate in services)
                {
                    if (string.Equals(candidate.Name, dependencyName, StringComparison.Ordinal))
                    {
                        match = candidate;
                        break;
                    }
                }

                bool fromEnumeration = match is not null;

                // Not in the enumeration, but it can be a unit of its own that was never
                // loaded, like an instance of a template. The manager is asked about it by
                // its exact name.
                match ??= QueryUnit(dependencyName + ServiceSuffix, OwnerToken);

                if (match is null)
                {
                    // The manager doesn't know the unit, for example a 'not-found' one.
                    // Skip it instead of emitting a controller whose status can't be read.
                    continue;
                }

                var dependent = new UnixServiceController { OwnerToken = OwnerToken };
                dependent.CopyFrom(match);
                if (fromEnumeration)
                {
                    // The enumeration's state can be old by now, and the unit can be gone
                    // since: the manager is asked, as it is for a piped record.
                    dependent.Refresh();
                    if (!dependent._exists)
                    {
                        continue;
                    }
                }

                dependent.OwnerToken = OwnerToken;
                dependent.AttachDisplaySettings();
                result.Add(dependent);
            }

            return result.ToArray();
        }

        // The bound for a command that is asked for through another controller, as a query
        // for a single unit or a listing is. The time a command is given is for one command,
        // so it's handed over; the moment a wait ends at stays for all of its commands.
        private CommandBound TakeBound()
        {
            CommandBound bound = _commandBound;
            if (bound.Time is not null)
            {
                _commandBound = default;
            }

            return bound;
        }

        private void Resolve()
        {
            if (_resolved)
            {
                return;
            }

            // The state is committed only once the manager has answered. A lookup that
            // failed half-way would otherwise leave the controller resolved and without
            // its service, so that later reads report a service as gone when all that
            // happened is that the manager didn't answer.
            UnixServiceController[] catalog;
            ServiceManagerKind managerKind;
            CommandBound bound = TakeBound();
            if (_nameFromUser)
            {
                // A name typed by a user is looked for across the managers.
                catalog = EnumerateServices(OwnerToken, onlyManager: null, out managerKind, bound);
            }
            else
            {
                // A service the manager reported stays with that manager. A failure of it is
                // reported as it is, instead of being answered by the service of another
                // manager that happens to have the same name.
                catalog = EnumerateServices(OwnerToken, ManagerKind, out managerKind, bound);
            }

            UnixServiceController? match = LookupName(Name, catalog, managerKind, OwnerToken, _nameFromUser, out _, bound);
            if (match is not null)
            {
                CopyFrom(match);
            }
            else
            {
                ManagerKind = managerKind;
                MarkGone();
            }

            AttachDisplaySettings();
        }

        /// <summary>
        /// Resolves the name a user gave for a service against an enumeration of the
        /// services, in this order: the exact name; for systemd, the name without its unit
        /// suffix; for systemd, the unit with exactly that name even when it isn't listed
        /// (an alias, or a template instance that was never loaded); and only then a
        /// differently cased name, since lookups aren't case-sensitive like on Windows.
        /// </summary>
        /// <param name="name">The name given for the service.</param>
        /// <param name="catalog">An enumeration of all services.</param>
        /// <param name="managerKind">The manager that reported the enumeration.</param>
        /// <param name="ownerToken">The token of the cmdlet invocation, if any.</param>
        /// <param name="typedByUser">Whether the name was typed by a user, in which case a
        /// differently cased name is accepted when there is no exact match. A name that the
        /// manager reported is only matched exactly.</param>
        /// <param name="byOtherName">Whether the service was matched under a name other than
        /// the one given: without its unit suffix, or in another case.</param>
        /// <param name="bound">What bounds the unit query, when a wait for a status asks for
        /// it, or nothing.</param>
        /// <returns>The service, or null when the name isn't known.</returns>
        private static UnixServiceController? LookupName(string name, UnixServiceController[] catalog, ServiceManagerKind managerKind, Guid? ownerToken, bool typedByUser, out bool byOtherName, CommandBound bound = default)
        {
            return LookupName(name, catalog, managerKind, unit => QueryUnit(unit, ownerToken, bound), typedByUser, out byOtherName);
        }

        /// <summary>
        /// Resolves the name a user gave for a service against the services of one manager,
        /// in the order described on the other overload,
        /// asking <paramref name="queryUnit"/> about a unit that isn't listed.
        /// </summary>
        /// <param name="name">The name given for the service.</param>
        /// <param name="catalog">The services of one manager. It can be empty for systemd,
        /// where the manager is asked about the unit then.</param>
        /// <param name="managerKind">The manager that reported them.</param>
        /// <param name="queryUnit">Asks the manager about a unit by its full name, and
        /// returns what it said, or null when it doesn't know the unit.</param>
        /// <param name="typedByUser">Whether the name was typed by a user, in which case the
        /// unit suffix is optional, a unit query is made, and a differently cased name is
        /// accepted when there's no exact match.</param>
        /// <param name="byOtherName">Whether the service was matched under a name other than
        /// the one given: without its unit suffix, or in another case.</param>
        /// <returns>The service, or null when the name isn't known.</returns>
        private static UnixServiceController? LookupName(string name, UnixServiceController[] catalog, ServiceManagerKind managerKind, Func<string, UnixServiceController?> queryUnit, bool typedByUser, out bool byOtherName)
        {
            bool isSystemd = managerKind == ServiceManagerKind.Systemd;
            byOtherName = false;

            // The unit suffix is a systemd naming detail and is only dropped for the
            // manager that answered, and only from a name typed by a user. The name of a
            // service the manager reported is already its name without the suffix: a unit
            // can itself end in '.service', which is then part of its name.
            string bareName = isSystemd && typedByUser ? UnixServiceParser.RemoveServiceSuffix(name) : name;

            UnixServiceController? match = MatchExact(catalog, name);
            if (match is null && typedByUser && !string.Equals(bareName, name, StringComparison.Ordinal))
            {
                // The service of the unit the name reads as, which is another one than that
                // of a service named exactly like the name.
                match = MatchExact(catalog, bareName);
                byOtherName = match is not null;
            }

            if (match is null && isSystemd)
            {
                // Not listed under this name. The exact unit is asked about before a
                // differently cased name is considered. Like for the catalog, the suffix
                // is only optional for a name typed by a user: a name the manager reported
                // is that of the unit with the suffix appended. Dropping it instead would
                // resolve a controller for a unit that is gone, 'foo.service.service', to
                // the distinct unit 'foo.service'.
                string unit = typedByUser ? UnitForTypedName(name) : name + ServiceSuffix;
                UnixServiceController? queried = queryUnit(unit);
                if (queried is not null)
                {
                    // A name the manager reported is to lead to its own unit. When it leads
                    // to another one, as an alias does, the service is gone, and the other
                    // one isn't taken for it.
                    if (!typedByUser && !string.Equals(queried.Name, name, StringComparison.Ordinal))
                    {
                        return null;
                    }

                    // Prefer the catalog entry so that the service looks the same as in
                    // Get-Service; a unit that isn't listed is taken from the query.
                    return MatchExact(catalog, queried.Name) ?? queried;
                }
            }

            if (match is not null || !typedByUser)
            {
                return match;
            }

            match = MatchIgnoreCase(catalog, bareName);
            byOtherName = match is not null;
            return match;
        }

        private static UnixServiceController? MatchExact(UnixServiceController[] services, string name)
        {
            foreach (UnixServiceController candidate in services)
            {
                if (string.Equals(candidate.Name, name, StringComparison.Ordinal))
                {
                    return candidate;
                }
            }

            return null;
        }

        private static UnixServiceController? MatchIgnoreCase(UnixServiceController[] services, string name)
        {
            // The Windows-style lookup for names typed by a user, used only when there is
            // no exact match.
            foreach (UnixServiceController candidate in services)
            {
                if (string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return candidate;
                }
            }

            return null;
        }

        private void CopyStateFrom(UnixServiceController source)
        {
            Name = source.Name;

            // The fields are copied directly: reading the properties could look up a
            // description that isn't there, which isn't this copy's business.
            _displayName = source._displayName;
            _description = source._description;
            _status = source._status;
            StatusKnown = source.StatusKnown;
            _statusAssumed = source._statusAssumed;
            _statusFromAction = source._statusFromAction;
            _stopPending = source._stopPending;
            _stopPendingProcessId = source._stopPendingProcessId;
            ProcessId = source.ProcessId;
            StartType = source.StartType;
            SubState = source.SubState;
            UnitFileState = source.UnitFileState;
            ManagerKind = source.ManagerKind;
            // The catalog the service came from is kept when the manager's answer doesn't
            // come from one, as the answer of a unit query doesn't. It's what dependencies
            // are resolved against: without it, every refreshed record would enumerate.
            _catalog = source._catalog ?? _catalog;
            _exists = source._exists;
            _stateAskedAt = source._stateAskedAt;
        }

        private void CopyFrom(UnixServiceController match)
        {
            // Adopt the canonical native name so that subsequent operations target the
            // service that was actually resolved, even when the lookup only matched
            // case-insensitively. A stop this controller asked for is its own to keep: the
            // service the manager reported knows nothing about it.
            bool stopPending = _stopPending;
            int? stoppedProcessId = _stopPendingProcessId;
            CopyStateFrom(match);
            _stateAskedAt = Volatile.Read(ref s_mutations);

            // From now on the name is the one the manager reported, not one typed by a user,
            // and the status is the manager's rather than one assumed after a command.
            _nameFromUser = false;
            _statusAssumed = false;
            _resolved = true;
            _dependentServices = null;
            _servicesDependedOn = null;

            // The manager reports the service again, so it isn't one that vanished.
            _vanishedWhileStopping = false;

            // A stop that the manager has reported as finished isn't pending any longer. Nor
            // is one the manager reports another process for: launchd starts a job with
            // KeepAlive again as soon as it goes, so the stop didn't hold. The process the
            // stop was asked of stays known for as long as the stop is pending, so that a
            // relaunch is told apart whenever it happens.
            _stopPending = stopPending
                && match._status != ServiceControllerStatus.Stopped
                && (stoppedProcessId is null || match.ProcessId is null || match.ProcessId == stoppedProcessId);
            _stopPendingProcessId = _stopPending ? stoppedProcessId : null;
        }

        private void AttachDisplaySettings()
        {
            if (_displayMemberSet is not null)
            {
                return;
            }

            PSObject serviceAsPSObj = PSObject.AsPSObject(this);
            PSMemberInfo[] defaultPropertySet = new PSMemberInfo[]
            {
                new PSPropertySet("DefaultDisplayPropertySet", new string[] { "Status", "Name", "DisplayName", "StartType" }),
            };
            serviceAsPSObj.Members.Add(new PSMemberSet("PSStandardMembers", defaultPropertySet));
            _displayMemberSet = serviceAsPSObj;
        }

        /// <summary>
        /// What bounds a command asked for of the manager: when it has to have answered, as
        /// one asked for by a wait for a status does, or the time it is given from its start,
        /// as the first one after such a wait that a query didn't answer in time is. And what
        /// is said when it didn't answer.
        /// </summary>
        private readonly struct CommandBound
        {
            public CommandBound(DateTime? deadline, TimeSpan? time, string? message)
            {
                Deadline = deadline;
                Time = time;
                Message = message;
            }

            /// <summary>When the command has to have answered, if it has to by a moment.</summary>
            public DateTime? Deadline { get; }

            /// <summary>The time the command is given from its start, if it is given one.</summary>
            public TimeSpan? Time { get; }

            /// <summary>What is said when the command didn't answer in time.</summary>
            public string? Message { get; }

            /// <summary>The moment the command has to have answered by, if it has to.</summary>
            public DateTime? DeadlineAt(DateTime now)
            {
                return Deadline ?? (Time is TimeSpan time ? now + time : null);
            }
        }
    }
}
#endif

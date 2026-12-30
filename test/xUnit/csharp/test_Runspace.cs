// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace PSTests.Sequential
{
    // NOTE: do not call AddCommand("out-host") after invoking or MergeMyResults,
    // otherwise Invoke will not return any objects
    public class RunspaceTests
    {
        private static readonly int count = 1;
        private static readonly string script = string.Format($"get-command get-command");

        [Fact]
        public void TestRunspaceWithPipeline()
        {
            using (Runspace runspace = RunspaceFactory.CreateRunspace())
            {
                runspace.Open();

                using (var pipeline = runspace.CreatePipeline(script))
                {
                    int objCount = 0;
                    foreach (var result in pipeline.Invoke())
                    {
                        ++objCount;
                        Assert.NotNull(result);
                    }

                    Assert.Equal(count, objCount);
                }

                runspace.Close();
            }
        }

        [Fact]
        public void TestRunspaceWithPowerShell()
        {
            using (var runspace = RunspaceFactory.CreateRunspace())
            {
                runspace.Open();

                using (PowerShell powerShell = PowerShell.Create())
                {
                    powerShell.Runspace = runspace;

                    powerShell.AddScript(script);

                    int objCount = 0;
                    foreach (var result in powerShell.Invoke())
                    {
                        ++objCount;
                        Assert.NotNull(result);
                    }

                    Assert.Equal(count, objCount);
                }

                runspace.Close();
            }
        }

        [Fact]
        public void TestRunspaceWithPowerShellAndInitialSessionState()
        {
            // CreateDefault2 is intentional.
            InitialSessionState iss = InitialSessionState.CreateDefault();

            // NOTE: instantiate custom host myHost for the next line to capture stdout and stderr output
            //       in addition to just the PSObjects
            using (Runspace runspace = RunspaceFactory.CreateRunspace(/*myHost,*/iss))
            {
                runspace.Open();
                using (PowerShell powerShell = PowerShell.Create())
                {
                    powerShell.Runspace = runspace;
                    powerShell.AddScript("Import-Module Microsoft.PowerShell.Utility -Force");
                    powerShell.AddScript(script);

                    int objCount = 0;

                    var results = powerShell.Invoke();

                    foreach (var result in results)
                    {
                        // this is how an object would be captured here and looked at,
                        // each result is a PSObject with the data from the pipeline
                        ++objCount;
                        Assert.NotNull(result);
                    }

                    Assert.Equal(count, objCount);
                }

                runspace.Close();
            }
        }

        [SkippableFact]
        public void TestAppDomainProcessExitEvenHandlerNotLeaking()
        {
            // Skip this flaky test for now.
            Skip.IfNot(false);

            Skip.IfNot(Platform.IsWindows);

            EventHandler eventHandler;
            Delegate[] delegates;
            FieldInfo field = typeof(AppContext).GetField("ProcessExit", BindingFlags.NonPublic | BindingFlags.Static);

            // Open runspace and invoke script.
            using (var ps = PowerShell.Create())
            {
                ps.AddScript("1").Invoke();
                eventHandler = (EventHandler)field.GetValue(null);
                delegates = eventHandler.GetInvocationList();
                Assert.Contains(delegates, d => d.Method.Name == "CurrentDomain_ProcessExit");
            }

            // Handler registered by PowerShell should be unregistered.
            eventHandler = (EventHandler)field.GetValue(null);
            delegates = eventHandler.GetInvocationList();
            Assert.DoesNotContain(delegates, d => d.Method.Name == "CurrentDomain_ProcessExit");
        }

        [Fact]
        public void TestConcurrentPulseDoesNotThrow()
        {
            const int threadCount = 8;
            const int iterations = 50;
            TimeSpan waitTimeout = TimeSpan.FromSeconds(30);

            using (var runspace = (RunspaceBase)RunspaceFactory.CreateRunspace())
            {
                runspace.Open();

                var exceptions = new ConcurrentQueue<Exception>();
                using var barrier = new Barrier(threadCount);

                var tasks = new Task[threadCount];
                for (int i = 0; i < threadCount; i++)
                {
                    tasks[i] = Task.Factory.StartNew(
                        () =>
                        {
                            for (int iteration = 0; iteration < iterations; iteration++)
                            {
                                Assert.True(barrier.SignalAndWait(waitTimeout), "Timed out waiting at pulse barrier.");
                                try
                                {
                                    runspace.Pulse();
                                }
                                catch (Exception ex)
                                {
                                    exceptions.Enqueue(ex);
                                }
                            }
                        },
                        CancellationToken.None,
                        TaskCreationOptions.LongRunning,
                        TaskScheduler.Default);
                }

                Assert.True(Task.WaitAll(tasks, waitTimeout), $"Timed out waiting for pulse tasks; exceptions: {exceptions.Count}");

                runspace.Close();
                Assert.True(SpinWait.SpinUntil(() => runspace.PulsePipeline == null, waitTimeout), "Timed out waiting for PulsePipeline to clear.");
                Assert.Empty(exceptions);
            }
        }

        [Fact]
        public void TestConcurrentAsyncEventsProcessedWithoutCrash()
        {
            const int threadCount = 8;
            const int eventsPerThread = 2;
            const int totalEvents = threadCount * eventsPerThread;
            TimeSpan waitTimeout = TimeSpan.FromSeconds(30);

            using (var runspace = (RunspaceBase)RunspaceFactory.CreateRunspace())
            {
                runspace.Open();

                using var processed = new CountdownEvent(totalEvents);
                PSEventSubscriber subscriber = runspace.Events.SubscribeEvent(
                    source: null,
                    eventName: null,
                    sourceIdentifier: "ConcurrentPulseTest",
                    data: null,
                    handlerDelegate: (_, _) => processed.Signal(),
                    supportEvent: false,
                    forwardEvent: false,
                    shouldQueueAndProcessInExecutionThread: true);

                try
                {
                    using var barrier = new Barrier(threadCount);
                    var tasks = new Task[threadCount];
                    for (int i = 0; i < threadCount; i++)
                    {
                        tasks[i] = Task.Factory.StartNew(
                            () =>
                            {
                                Assert.True(barrier.SignalAndWait(waitTimeout), "Timed out waiting at event-generation barrier.");
                                for (int j = 0; j < eventsPerThread; j++)
                                {
                                    runspace.Events.GenerateEvent(
                                        "ConcurrentPulseTest",
                                        sender: null,
                                        args: Array.Empty<object>(),
                                        extraData: null,
                                        processInCurrentThread: false,
                                        waitForCompletionInCurrentThread: false);
                                }
                            },
                            CancellationToken.None,
                            TaskCreationOptions.LongRunning,
                            TaskScheduler.Default);
                    }

                    Assert.True(Task.WaitAll(tasks, waitTimeout), "Timed out waiting for event-generation tasks.");

                    // Periodically pulse while waiting so this crash-regression test does not
                    // depend on the separate post-drain fast-path event-delivery race.
                    Stopwatch sw = Stopwatch.StartNew();
                    while (!processed.Wait(TimeSpan.FromMilliseconds(100)) && sw.Elapsed < waitTimeout)
                    {
                        runspace.Pulse();
                    }

                    Assert.True(
                        processed.IsSet,
                        $"Timed out waiting for events; remaining: {processed.CurrentCount}, runspaceState: {runspace.RunspaceStateInfo.State}");
                }
                finally
                {
                    runspace.Events.UnsubscribeEvent(subscriber);
                    runspace.Close();
                }
            }
        }

        [Fact]
        public void TestConcurrentPulseWithForegroundPipelineAndClose()
        {
            const int pulseThreads = 4;
            const int iterations = 25;
            TimeSpan waitTimeout = TimeSpan.FromSeconds(30);

            using (var runspace = (RunspaceBase)RunspaceFactory.CreateRunspace())
            {
                runspace.Open();

                var exceptions = new ConcurrentQueue<Exception>();
                using var stopSignal = new ManualResetEventSlim(false);

                var pulseTasks = new Task[pulseThreads];
                for (int i = 0; i < pulseThreads; i++)
                {
                    pulseTasks[i] = Task.Factory.StartNew(
                        () =>
                        {
                            while (!stopSignal.IsSet)
                            {
                                try
                                {
                                    runspace.Pulse();
                                }
                                catch (Exception ex)
                                {
                                    exceptions.Enqueue(ex);
                                }
                            }
                        },
                        CancellationToken.None,
                        TaskCreationOptions.LongRunning,
                        TaskScheduler.Default);
                }

                try
                {
                    for (int i = 0; i < iterations; i++)
                    {
                        using var pipeline = runspace.CreatePipeline("1");
                        pipeline.Invoke();
                    }

                    runspace.Close();
                }
                finally
                {
                    stopSignal.Set();
                    Assert.True(Task.WaitAll(pulseTasks, waitTimeout), "Timed out waiting for pulse tasks after close.");
                }

                Assert.True(SpinWait.SpinUntil(() => runspace.PulsePipeline == null, waitTimeout), "Timed out waiting for PulsePipeline to clear.");
                Assert.Empty(exceptions);
            }
        }

        [Fact]
        public void TestPulseDuringActivePulseReturnsWithoutBlocking()
        {
            TimeSpan waitTimeout = TimeSpan.FromSeconds(15);

            using (var runspace = (RunspaceBase)RunspaceFactory.CreateRunspace())
            {
                runspace.Open();

                using var firstHandlerEntered = new ManualResetEventSlim(false);
                using var releaseFirstHandler = new ManualResetEventSlim(false);
                using var firstHandlerCompleted = new ManualResetEventSlim(false);
                bool firstHandlerReleasedInTime = false;

                PSEventSubscriber subscriber = runspace.Events.SubscribeEvent(
                    source: null,
                    eventName: null,
                    sourceIdentifier: "ActivePulseNonBlockingTest",
                    data: null,
                    handlerDelegate: (_, _) =>
                    {
                        firstHandlerEntered.Set();
                        firstHandlerReleasedInTime = releaseFirstHandler.Wait(waitTimeout);
                        firstHandlerCompleted.Set();
                    },
                    supportEvent: false,
                    forwardEvent: false,
                    shouldQueueAndProcessInExecutionThread: true);

                try
                {
                    runspace.Events.GenerateEvent(
                        "ActivePulseNonBlockingTest",
                        sender: null,
                        args: Array.Empty<object>(),
                        extraData: null,
                        processInCurrentThread: false,
                        waitForCompletionInCurrentThread: false);

                    Assert.True(firstHandlerEntered.Wait(waitTimeout), "Timed out waiting for first pulse event handler.");

                    // Calling Pulse() while the pulse pipeline is actively running must return promptly
                    // without blocking or throwing.
                    Task concurrentPulse = Task.Run(() => runspace.Pulse());
                    Assert.True(concurrentPulse.Wait(waitTimeout), "Concurrent Pulse() blocked while PulsePipeline was active.");

                    releaseFirstHandler.Set();

                    Assert.True(firstHandlerCompleted.Wait(waitTimeout), "Timed out waiting for first pulse event handler to complete.");
                    Assert.True(firstHandlerReleasedInTime, "First pulse handler timed out before releaseFirstHandler was signaled.");
                    Assert.True(SpinWait.SpinUntil(() => runspace.PulsePipeline == null, waitTimeout), "Timed out waiting for PulsePipeline to clear.");
                }
                finally
                {
                    releaseFirstHandler.Set();
                    runspace.Events.UnsubscribeEvent(subscriber);
                    runspace.Close();
                }
            }
        }

        [Fact]
        public void TestReleasePulsePipelineProcessesDeferredRePulseRequest()
        {
            TimeSpan waitTimeout = TimeSpan.FromSeconds(15);

            using (var runspace = (RunspaceBase)RunspaceFactory.CreateRunspace())
            {
                runspace.Open();

                using var eventProcessed = new ManualResetEventSlim(false);
                PSEventSubscriber subscriber = runspace.Events.SubscribeEvent(
                    source: null,
                    eventName: null,
                    sourceIdentifier: "ReleasePulseRePulseTest",
                    data: null,
                    handlerDelegate: (_, _) => eventProcessed.Set(),
                    supportEvent: false,
                    forwardEvent: false,
                    shouldQueueAndProcessInExecutionThread: true);

                PipelineBase pendingPulse = runspace.CreatePulsePipeline();

                try
                {
                    // Simulate a reserved pulse pipeline before it enters RunningPipelines
                    // (or after removal and before ReleasePulsePipeline).
                    PropertyInfo pulseProperty = typeof(RunspaceBase).GetProperty(
                        nameof(RunspaceBase.PulsePipeline),
                        BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert.NotNull(pulseProperty);
                    pulseProperty.SetValue(runspace, pendingPulse);

                    runspace.Events.GenerateEvent(
                        "ReleasePulseRePulseTest",
                        sender: null,
                        args: Array.Empty<object>(),
                        extraData: null,
                        processInCurrentThread: true,
                        waitForCompletionInCurrentThread: false);

                    Assert.False(eventProcessed.IsSet);
                    Assert.Same(pendingPulse, runspace.PulsePipeline);

                    // Releasing ownership must queue the deferred follow-up pulse and process the event
                    // without another explicit Pulse() call.
                    runspace.ReleasePulsePipeline(pendingPulse);
                    pendingPulse.Dispose();

                    Assert.True(eventProcessed.Wait(waitTimeout), "Timed out waiting for ReleasePulsePipeline to process deferred event.");
                    Assert.True(SpinWait.SpinUntil(() => runspace.PulsePipeline == null, waitTimeout), "Timed out waiting for PulsePipeline to clear.");
                }
                finally
                {
                    runspace.ReleasePulsePipeline(pendingPulse);
                    pendingPulse.Dispose();
                    runspace.Events.UnsubscribeEvent(subscriber);
                    runspace.Close();
                }
            }
        }

        [Fact]
        public void TestAvailabilityChangedBusyEventDoesNotTriggerRedundantFollowUpPulse()
        {
            TimeSpan waitTimeout = TimeSpan.FromSeconds(15);

            using (var runspace = (RunspaceBase)RunspaceFactory.CreateRunspace())
            {
                runspace.Open();

                using var eventProcessed = new ManualResetEventSlim(false);
                using var firstCycleCompleted = new ManualResetEventSlim(false);
                using var extraBusyObserved = new ManualResetEventSlim(false);
                int busyCount = 0;

                PSEventSubscriber subscriber = runspace.Events.SubscribeEvent(
                    source: null,
                    eventName: null,
                    sourceIdentifier: "BusyEventNoLoopTest",
                    data: null,
                    handlerDelegate: (_, _) => eventProcessed.Set(),
                    supportEvent: false,
                    forwardEvent: false,
                    shouldQueueAndProcessInExecutionThread: true);

                EventHandler<RunspaceAvailabilityEventArgs> onAvailabilityChanged = (_, args) =>
                {
                    if (args.RunspaceAvailability == RunspaceAvailability.Busy)
                    {
                        // Synchronously generating an event inside AvailabilityChanged(Busy) must
                        // be drained by the active pulse without scheduling redundant follow-up pulses.
                        int count = Interlocked.Increment(ref busyCount);
                        if (count == 1)
                        {
                            runspace.Events.GenerateEvent(
                                "BusyEventNoLoopTest",
                                sender: null,
                                args: Array.Empty<object>(),
                                extraData: null,
                                processInCurrentThread: true,
                                waitForCompletionInCurrentThread: false);
                        }
                        else
                        {
                            extraBusyObserved.Set();
                        }
                    }
                    else if (args.RunspaceAvailability == RunspaceAvailability.Available)
                    {
                        firstCycleCompleted.Set();
                    }
                };

                runspace.AvailabilityChanged += onAvailabilityChanged;
                try
                {
                    runspace.Pulse();

                    Assert.True(eventProcessed.Wait(waitTimeout), "Timed out waiting for event generated during Busy callback.");
                    Assert.True(firstCycleCompleted.Wait(waitTimeout), "Timed out waiting for pulse cycle completion.");
                    Assert.True(SpinWait.SpinUntil(() => runspace.PulsePipeline == null, waitTimeout), "Timed out waiting for PulsePipeline to clear.");
                    Assert.False(extraBusyObserved.Wait(TimeSpan.FromMilliseconds(200)), "Unexpected redundant follow-up pulse observed.");
                    Assert.Equal(1, Volatile.Read(ref busyCount));
                }
                finally
                {
                    runspace.AvailabilityChanged -= onAvailabilityChanged;
                    runspace.Events.UnsubscribeEvent(subscriber);
                    runspace.Close();
                }
            }
        }

        [Fact]
        public void TestAvailabilityChangedCallbackCanQueueAndWaitOnAsyncEventWithoutDeadlock()
        {
            TimeSpan waitTimeout = TimeSpan.FromSeconds(15);

            using (var runspace = (RunspaceBase)RunspaceFactory.CreateRunspace())
            {
                runspace.Open();

                using var firstEventProcessed = new ManualResetEventSlim(false);
                using var secondEventProcessed = new ManualResetEventSlim(false);
                using var callbackFinished = new ManualResetEventSlim(false);
                int processedCount = 0;
                bool secondEventProcessedInsideCallback = false;

                PSEventSubscriber subscriber = runspace.Events.SubscribeEvent(
                    source: null,
                    eventName: null,
                    sourceIdentifier: "AvailabilityCallbackDeadlockTest",
                    data: null,
                    handlerDelegate: (_, _) =>
                    {
                        int count = Interlocked.Increment(ref processedCount);
                        if (count == 1)
                        {
                            firstEventProcessed.Set();
                        }
                        else if (count == 2)
                        {
                            secondEventProcessed.Set();
                        }
                    },
                    supportEvent: false,
                    forwardEvent: false,
                    shouldQueueAndProcessInExecutionThread: true);

                int callbackTriggered = 0;
                EventHandler<RunspaceAvailabilityEventArgs> onAvailabilityChanged = (_, args) =>
                {
                    if (args.RunspaceAvailability == RunspaceAvailability.Available &&
                        firstEventProcessed.IsSet &&
                        Interlocked.CompareExchange(ref callbackTriggered, 1, 0) == 0)
                    {
                        runspace.Events.GenerateEvent(
                            "AvailabilityCallbackDeadlockTest",
                            sender: null,
                            args: Array.Empty<object>(),
                            extraData: null,
                            processInCurrentThread: false,
                            waitForCompletionInCurrentThread: false);

                        // PulsePipeline must already be released before AvailabilityChanged fires,
                        // otherwise waiting here for the async event would deadlock.
                        secondEventProcessedInsideCallback = secondEventProcessed.Wait(waitTimeout);
                        callbackFinished.Set();
                    }
                };

                runspace.AvailabilityChanged += onAvailabilityChanged;
                try
                {
                    runspace.Events.GenerateEvent(
                        "AvailabilityCallbackDeadlockTest",
                        sender: null,
                        args: Array.Empty<object>(),
                        extraData: null,
                        processInCurrentThread: false,
                        waitForCompletionInCurrentThread: false);

                    Assert.True(firstEventProcessed.Wait(waitTimeout), "Timed out waiting for first event.");
                    Assert.True(callbackFinished.Wait(waitTimeout), "Timed out waiting for AvailabilityChanged callback.");
                    Assert.True(secondEventProcessedInsideCallback, "Second async event deadlocked inside AvailabilityChanged(Available) callback.");
                    Assert.True(SpinWait.SpinUntil(() => runspace.PulsePipeline == null, waitTimeout), "Timed out waiting for PulsePipeline to clear.");
                }
                finally
                {
                    runspace.AvailabilityChanged -= onAvailabilityChanged;
                    runspace.Events.UnsubscribeEvent(subscriber);
                    runspace.Close();
                }
            }
        }

        [Fact]
        public void TestSessionStateProxyRetryAcrossSuccessivePulsesDoesNotDeadlock()
        {
            TimeSpan waitTimeout = TimeSpan.FromSeconds(15);

            using (var runspace = (RunspaceBase)RunspaceFactory.CreateRunspace())
            {
                runspace.Open();
                runspace.SessionStateProxy.SetVariable("proxyCheck", 42);

                using var firstPulseEntered = new ManualResetEventSlim(false);
                using var releaseFirstPulse = new ManualResetEventSlim(false);
                using var proxyWaitEntered = new ManualResetEventSlim(false);
                bool firstPulseReleasedInTime = false;
                bool syncRootHeldDuringWait = false;
                int waitCount = 0;

                runspace.OnWaitingForPulsePipeline = () =>
                {
                    Interlocked.Increment(ref waitCount);
                    if (Monitor.IsEntered(runspace.SyncRoot))
                    {
                        syncRootHeldDuringWait = true;
                    }

                    proxyWaitEntered.Set();
                };

                using var stopPulses = new ManualResetEventSlim(false);
                var exceptions = new ConcurrentQueue<Exception>();
                int pulseCalls = 0;

                PSEventSubscriber subscriber = runspace.Events.SubscribeEvent(
                    source: null,
                    eventName: null,
                    sourceIdentifier: "ProxyRetryPulseTest",
                    data: null,
                    handlerDelegate: (_, _) =>
                    {
                        if (Interlocked.Increment(ref pulseCalls) == 1)
                        {
                            firstPulseEntered.Set();
                            firstPulseReleasedInTime = releaseFirstPulse.Wait(waitTimeout);
                        }

                        // Synchronously generate a follow-up event while inside a pulse.
                        runspace.Events.GenerateEvent(
                            "ProxyRetryPulseInner",
                            sender: null,
                            args: Array.Empty<object>(),
                            extraData: null,
                            processInCurrentThread: true,
                            waitForCompletionInCurrentThread: false);
                    },
                    supportEvent: false,
                    forwardEvent: false,
                    shouldQueueAndProcessInExecutionThread: true);

                PSEventSubscriber innerSubscriber = runspace.Events.SubscribeEvent(
                    source: null,
                    eventName: null,
                    sourceIdentifier: "ProxyRetryPulseInner",
                    data: null,
                    handlerDelegate: (_, _) => { },
                    supportEvent: false,
                    forwardEvent: false,
                    shouldQueueAndProcessInExecutionThread: true);

                Task proxyTask = null;
                Task pulseDriver = null;
                try
                {
                    runspace.Events.GenerateEvent(
                        "ProxyRetryPulseTest",
                        sender: null,
                        args: Array.Empty<object>(),
                        extraData: null,
                        processInCurrentThread: false,
                        waitForCompletionInCurrentThread: false);

                    Assert.True(firstPulseEntered.Wait(waitTimeout), "Timed out waiting for first pulse.");

                    proxyTask = Task.Factory.StartNew(
                        () =>
                        {
                            for (int i = 0; i < 20; i++)
                            {
                                object value = runspace.SessionStateProxy.GetVariable("proxyCheck");
                                Assert.Equal(42, value);
                            }
                        },
                        CancellationToken.None,
                        TaskCreationOptions.LongRunning,
                        TaskScheduler.Default);

                    Assert.True(proxyWaitEntered.Wait(waitTimeout), "Timed out waiting for SessionStateProxy to wait on pulse.");

                    pulseDriver = Task.Factory.StartNew(
                        () =>
                        {
                            while (!stopPulses.IsSet)
                            {
                                try
                                {
                                    runspace.Events.GenerateEvent(
                                        "ProxyRetryPulseTest",
                                        sender: null,
                                        args: Array.Empty<object>(),
                                        extraData: null,
                                        processInCurrentThread: false,
                                        waitForCompletionInCurrentThread: false);
                                    runspace.Pulse();
                                    Thread.Sleep(1);
                                }
                                catch (Exception ex)
                                {
                                    exceptions.Enqueue(ex);
                                }
                            }
                        },
                        CancellationToken.None,
                        TaskCreationOptions.LongRunning,
                        TaskScheduler.Default);

                    releaseFirstPulse.Set();

                    Assert.True(proxyTask.Wait(waitTimeout), "SessionStateProxy.GetVariable deadlocked across successive pulses.");
                    Assert.True(firstPulseReleasedInTime, "First pulse handler timed out before release.");
                    Assert.True(Volatile.Read(ref waitCount) >= 1, "Expected SessionStateProxy to wait on at least one pulse.");
                    Assert.False(syncRootHeldDuringWait, "SyncRoot remained held when waiting for a pulse pipeline.");
                    Assert.Empty(exceptions);
                }
                finally
                {
                    releaseFirstPulse.Set();
                    stopPulses.Set();
                    if (pulseDriver != null)
                    {
                        Assert.True(pulseDriver.Wait(waitTimeout), "Timed out waiting for pulse driver task.");
                    }

                    if (proxyTask != null)
                    {
                        Assert.True(proxyTask.Wait(waitTimeout), "Timed out waiting for proxy task in cleanup.");
                    }

                    runspace.OnWaitingForPulsePipeline = null;
                    runspace.Events.UnsubscribeEvent(innerSubscriber);
                    runspace.Events.UnsubscribeEvent(subscriber);
                    runspace.Close();
                }
            }
        }

        [Fact]
        public void TestDisposingNeverStartedPulsePipelineDoesNotUpdateAvailabilityOrThrowWhenClosed()
        {
            TimeSpan waitTimeout = TimeSpan.FromSeconds(15);

            using (var runspace = (RunspaceBase)RunspaceFactory.CreateRunspace())
            {
                runspace.Open();

                using var foregroundEntered = new ManualResetEventSlim(false);
                using var releaseForeground = new ManualResetEventSlim(false);
                bool foregroundReleasedInTime = false;
                using var foreground = runspace.CreatePipeline();

                Action holdForeground = () =>
                {
                    foregroundEntered.Set();
                    foregroundReleasedInTime = releaseForeground.Wait(waitTimeout);
                };
                var cmd = new Command("param($fn) $fn.Invoke()", isScript: true);
                cmd.Parameters.Add(null, holdForeground);
                foreground.Commands.Add(cmd);

                Task foregroundTask = Task.Factory.StartNew(
                    () => foreground.Invoke(),
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default);

                try
                {
                    Assert.True(foregroundEntered.Wait(waitTimeout), "Timed out waiting for foreground pipeline.");
                    Assert.Equal(RunspaceAvailability.Busy, runspace.RunspaceAvailability);

                    // Transition the foreground pipeline to Stopping while its handler remains blocked.
                    // In Stopping state, calling Stop() on an unused pulse pipeline would wrongly
                    // transition RunspaceAvailability to Available.
                    foreground.StopAsync();
                    Assert.True(
                        SpinWait.SpinUntil(() => foreground.PipelineStateInfo.State == PipelineState.Stopping, waitTimeout),
                        "Timed out waiting for foreground pipeline to enter Stopping state.");
                    Assert.Equal(RunspaceAvailability.Busy, runspace.RunspaceAvailability);

                    PipelineBase neverStartedPulse = runspace.CreatePulsePipeline();
                    neverStartedPulse.Dispose();

                    // Disposing a never-started pulse pipeline must not alter the stopping foreground pipeline's availability.
                    Assert.Equal(RunspaceAvailability.Busy, runspace.RunspaceAvailability);

                    releaseForeground.Set();
                    Assert.True(foregroundTask.Wait(waitTimeout), "Timed out waiting for foreground pipeline to complete.");
                    Assert.True(foregroundReleasedInTime, "Foreground pipeline timed out before release.");

                    // Disposing a never-started pulse pipeline while Close() has cleared _engine and availability
                    // is still Busy must not call Stop()/UpdateRunspaceAvailability or throw NullReferenceException.
                    PipelineBase closeRacePulse = runspace.CreatePulsePipeline();
                    runspace.Close();
                    runspace.UpdateRunspaceAvailability(RunspaceAvailability.Busy, raiseEvent: false);
                    closeRacePulse.Dispose();
                    Assert.Equal(RunspaceAvailability.Busy, runspace.RunspaceAvailability);
                }
                finally
                {
                    releaseForeground.Set();
                    Assert.True(foregroundTask.Wait(waitTimeout), "Timed out waiting for foreground pipeline in cleanup.");
                    if (runspace.RunspaceStateInfo.State == RunspaceState.Opened)
                    {
                        runspace.Close();
                    }
                }
            }
        }

        [Fact]
        public void TestRejectedPulsePipelineDoesNotCloseForegroundErrorStream()
        {
            TimeSpan waitTimeout = TimeSpan.FromSeconds(15);

            using (var runspace = (RunspaceBase)RunspaceFactory.CreateRunspace())
            {
                runspace.Open();

                using var foregroundEntered = new ManualResetEventSlim(false);
                using var releaseForeground = new ManualResetEventSlim(false);
                bool foregroundReleasedInTime = false;

                // 1. Create the foreground pipeline first (binding its streams to ExecutionContext).
                using var foreground = runspace.CreatePipeline();
                Action runWithScriptBlockError = () =>
                {
                    foregroundEntered.Set();
                    foregroundReleasedInTime = releaseForeground.Wait(waitTimeout);
                    ScriptBlock.Create("Write-Error 'foreground-error'").Invoke();
                };
                var cmd = new Command("param($fn) $fn.Invoke()", isScript: true);
                cmd.Parameters.Add(null, runWithScriptBlockError);
                foreground.Commands.Add(cmd);

                // 2. Create a pulse pipeline before the foreground pipeline starts invoking.
                PipelineBase rejectedPulse = runspace.CreatePulsePipeline();

                // 3. Foreground pipeline wins invocation; pulse is rejected and disposed.
                Task foregroundTask = Task.Factory.StartNew(
                    () => foreground.Invoke(),
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default);

                try
                {
                    Assert.True(foregroundEntered.Wait(waitTimeout), "Timed out waiting for foreground pipeline.");
                    Assert.Throws<PSInvalidOperationException>(() => rejectedPulse.Invoke());
                    rejectedPulse.Dispose();

                    // 4. Release foreground so ScriptBlock.Invoke writes an error via ExecutionContext.ExternalErrorOutput.
                    releaseForeground.Set();
                    Assert.True(foregroundTask.Wait(waitTimeout), "Timed out waiting for foreground pipeline to complete.");
                    Assert.True(foregroundReleasedInTime, "Foreground pipeline timed out before release.");

                    var errors = foreground.Error.ReadToEnd();
                    Assert.Single(errors);
                    var errorRecord = Assert.IsType<ErrorRecord>(((PSObject)errors[0]).BaseObject);
                    Assert.Equal("foreground-error", errorRecord.Exception.Message);
                }
                finally
                {
                    rejectedPulse.Dispose();
                    releaseForeground.Set();
                    Assert.True(foregroundTask.Wait(waitTimeout), "Timed out waiting for foreground pipeline in cleanup.");
                    runspace.Close();
                }
            }
        }

        [Fact]
        public void TestPulseAndForegroundNestedPipelineClassification()
        {
            TimeSpan waitTimeout = TimeSpan.FromSeconds(15);

            using (var runspace = (RunspaceBase)RunspaceFactory.CreateRunspace())
            {
                runspace.Open();

                using var pulseNestedEntered = new ManualResetEventSlim(false);
                using var releasePulseNested = new ManualResetEventSlim(false);
                bool pulseNestedObserved = false;
                bool topLevelCompletedAfterPulse = false;

                // First verify a foreground pipeline + nested pipeline is not classified as a pulse pipeline
                // and rejects concurrent top-level invocations.
                bool foregroundNestedObserved = true;
                PSInvalidOperationException concurrentInvokeEx = null;
                using (var foreground = runspace.CreatePipeline())
                {
                    Action checkInsideNested = () =>
                    {
                        Assert.True(runspace.TryGetRunningPipelineState(out Pipeline active, out bool isPulse));
                        Assert.True(active.IsNested);
                        foregroundNestedObserved = isPulse;
                        Task concurrentTask = Task.Run(
                            () =>
                            {
                                using var concurrent = runspace.CreatePipeline("1");
                                concurrent.Invoke();
                            });
                        Assert.True(
                            SpinWait.SpinUntil(() => concurrentTask.IsCompleted, waitTimeout),
                            "Timed out waiting for concurrent invocation to fail.");
                        var aggEx = Assert.Throws<AggregateException>(() => concurrentTask.Wait());
                        concurrentInvokeEx = Assert.IsType<PSInvalidOperationException>(aggEx.InnerException);
                    };
                    Action checkForegroundNested = () =>
                    {
                        using var nested = runspace.CreateNestedPipeline();
                        var nestedCmd = new Command("param($fn) $fn.Invoke()", isScript: true);
                        nestedCmd.Parameters.Add(null, checkInsideNested);
                        nested.Commands.Add(nestedCmd);
                        nested.Invoke();
                    };
                    var cmd = new Command("param($fn) $fn.Invoke()", isScript: true);
                    cmd.Parameters.Add(null, checkForegroundNested);
                    foreground.Commands.Add(cmd);
                    foreground.Invoke();
                    Assert.False(foregroundNestedObserved);
                    Assert.NotNull(concurrentInvokeEx);
                }

                // Now verify a nested pipeline inside a pulse IS classified as pulse-owned.
                bool nestedReleasedInTime = false;
                PSEventSubscriber subscriber = runspace.Events.SubscribeEvent(
                    source: null,
                    eventName: null,
                    sourceIdentifier: "NestedPulseHook",
                    data: null,
                    handlerDelegate: (_, _) =>
                    {
                        using var nested = runspace.CreateNestedPipeline();
                        Action waitInNested = () =>
                        {
                            if (runspace.TryGetRunningPipelineState(out Pipeline active, out bool isPulse) &&
                                active.IsNested &&
                                isPulse)
                            {
                                pulseNestedEntered.Set();
                                nestedReleasedInTime = releasePulseNested.Wait(waitTimeout);
                            }
                        };
                        var cmd = new Command("param($fn) $fn.Invoke()", isScript: true);
                        cmd.Parameters.Add(null, waitInNested);
                        nested.Commands.Add(cmd);
                        nested.Invoke();
                        pulseNestedObserved = true;
                    },
                    supportEvent: false,
                    forwardEvent: false,
                    shouldQueueAndProcessInExecutionThread: true);

                try
                {
                    using var waitingForPulse = new ManualResetEventSlim(false);
                    runspace.OnWaitingForPulsePipeline = () => waitingForPulse.Set();

                    runspace.Events.GenerateEvent(
                        "NestedPulseHook",
                        sender: null,
                        args: Array.Empty<object>(),
                        extraData: null,
                        processInCurrentThread: false,
                        waitForCompletionInCurrentThread: false);

                    Assert.True(pulseNestedEntered.Wait(waitTimeout), "Timed out waiting for pulse nested pipeline.");

                    Task foregroundTask = Task.Factory.StartNew(
                        () =>
                        {
                            using var topLevel = runspace.CreatePipeline("1");
                            topLevel.Invoke();
                            topLevelCompletedAfterPulse = true;
                        },
                        CancellationToken.None,
                        TaskCreationOptions.LongRunning,
                        TaskScheduler.Default);

                    // Wait deterministically until topLevel.Invoke() classifies the nested pipeline
                    // as pulse-owned and reaches WaitForFinishofPipelines().
                    Assert.True(waitingForPulse.Wait(waitTimeout), "Timed out waiting for top-level pipeline to enter pulse wait.");
                    Assert.False(foregroundTask.IsCompleted);

                    releasePulseNested.Set();
                    Assert.True(foregroundTask.Wait(waitTimeout), "Timed out waiting for top-level pipeline after pulse release.");
                    Assert.True(nestedReleasedInTime, "Nested pulse handler timed out before releasePulseNested was signaled.");
                    Assert.True(topLevelCompletedAfterPulse);
                    Assert.True(pulseNestedObserved);
                    Assert.False(runspace.TryGetRunningPipelineState(out _, out bool isPulseAfter));
                    Assert.False(isPulseAfter);
                }
                finally
                {
                    runspace.OnWaitingForPulsePipeline = null;
                    releasePulseNested.Set();
                    runspace.Events.UnsubscribeEvent(subscriber);
                    runspace.Close();
                }
            }
        }
    }
}

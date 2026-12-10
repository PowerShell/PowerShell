// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Concurrent;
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
                    Assert.True(
                        processed.Wait(waitTimeout),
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
        public void TestPulseDuringActivePulseTriggersFollowUpPulseWithoutBlockingCaller()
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
                    sourceIdentifier: "ActivePulseRePulseTest",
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
                        "ActivePulseRePulseTest",
                        sender: null,
                        args: Array.Empty<object>(),
                        extraData: null,
                        processInCurrentThread: false,
                        waitForCompletionInCurrentThread: false);

                    Assert.True(firstHandlerEntered.Wait(waitTimeout), "Timed out waiting for first pulse event handler.");

                    // Calling Pulse() while the pulse pipeline is actively running must set _rePulseRequested
                    // and return promptly without blocking or throwing.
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
        public void TestPulseAfterFinalEventDrainTriggersFollowUpPulse()
        {
            TimeSpan waitTimeout = TimeSpan.FromSeconds(15);

            using (var runspace = (RunspaceBase)RunspaceFactory.CreateRunspace())
            {
                runspace.Open();

                using var firstEventProcessed = new ManualResetEventSlim(false);
                using var postDrainHookFinished = new ManualResetEventSlim(false);
                using var secondEventProcessed = new ManualResetEventSlim(false);
                int processedCount = 0;

                PSEventSubscriber subscriber = runspace.Events.SubscribeEvent(
                    source: null,
                    eventName: null,
                    sourceIdentifier: "PostDrainRePulseTest",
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

                int hookedPostDrain = 0;
                bool postDrainQueued = false;
                EventHandler<RunspaceAvailabilityEventArgs> onAvailabilityChanged = (_, args) =>
                {
                    // When the first pulse completes, RaisePipelineStateEvents fires AvailabilityChanged
                    // after ProcessPendingActions() has already drained, while PulsePipeline is still
                    // non-null prior to Pulse()'s finally block. Queuing an event here can only be
                    // processed if Pulse() honors _rePulseRequested and runs a follow-up pulse.
                    if (args.RunspaceAvailability == RunspaceAvailability.Available &&
                        firstEventProcessed.IsSet &&
                        Interlocked.CompareExchange(ref hookedPostDrain, 1, 0) == 0)
                    {
                        Task queueOnOtherThread = Task.Run(
                            () =>
                            {
                                runspace.Events.GenerateEvent(
                                    "PostDrainRePulseTest",
                                    sender: null,
                                    args: Array.Empty<object>(),
                                    extraData: null,
                                    processInCurrentThread: true,
                                    waitForCompletionInCurrentThread: false);
                            });
                        postDrainQueued = queueOnOtherThread.Wait(waitTimeout);
                        postDrainHookFinished.Set();
                    }
                };

                runspace.AvailabilityChanged += onAvailabilityChanged;
                try
                {
                    runspace.Events.GenerateEvent(
                        "PostDrainRePulseTest",
                        sender: null,
                        args: Array.Empty<object>(),
                        extraData: null,
                        processInCurrentThread: false,
                        waitForCompletionInCurrentThread: false);

                    Assert.True(firstEventProcessed.Wait(waitTimeout), "Timed out waiting for first event.");
                    Assert.True(postDrainHookFinished.Wait(waitTimeout), "Timed out waiting for post-drain hook.");
                    Assert.True(postDrainQueued, "Timed out queuing post-drain event.");
                    Assert.True(secondEventProcessed.Wait(waitTimeout), "Timed out waiting for post-drain follow-up pulse to process second event.");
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
                        foregroundNestedObserved = runspace.IsPulsePipelineRunning();
                        Task concurrentTask = Task.Run(() =>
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
                            if (runspace.IsPulsePipelineRunning())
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
                    Assert.False(runspace.IsPulsePipelineRunning());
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

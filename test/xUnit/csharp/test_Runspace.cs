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

            using (var runspace = (RunspaceBase)RunspaceFactory.CreateRunspace())
            {
                runspace.Open();

                var exceptions = new ConcurrentQueue<Exception>();
                using var barrier = new Barrier(threadCount);

                var tasks = new Task[threadCount];
                for (int i = 0; i < threadCount; i++)
                {
                    tasks[i] = Task.Run(() =>
                    {
                        for (int iteration = 0; iteration < iterations; iteration++)
                        {
                            barrier.SignalAndWait();
                            try
                            {
                                runspace.Pulse();
                            }
                            catch (Exception ex)
                            {
                                exceptions.Enqueue(ex);
                            }
                        }
                    });
                }

                Task.WaitAll(tasks);

                Assert.Empty(exceptions);
                Assert.Null(runspace.PulsePipeline);

                runspace.Close();
            }
        }

        [Fact]
        public void TestConcurrentAsyncEventsProcessedWithoutCrash()
        {
            const int threadCount = 8;
            const int eventsPerThread = 2;
            const int totalEvents = threadCount * eventsPerThread;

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
                        tasks[i] = Task.Run(() =>
                        {
                            barrier.SignalAndWait();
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
                        });
                    }

                    Task.WaitAll(tasks);
                    Assert.True(processed.Wait(TimeSpan.FromSeconds(15)), $"Timed out waiting for events; remaining: {processed.CurrentCount}");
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

            using (var runspace = (RunspaceBase)RunspaceFactory.CreateRunspace())
            {
                runspace.Open();

                var exceptions = new ConcurrentQueue<Exception>();
                using var stopSignal = new ManualResetEventSlim(false);

                var pulseTasks = new Task[pulseThreads];
                for (int i = 0; i < pulseThreads; i++)
                {
                    pulseTasks[i] = Task.Run(() =>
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
                    });
                }

                for (int i = 0; i < iterations; i++)
                {
                    using var pipeline = runspace.CreatePipeline("1");
                    pipeline.Invoke();
                }

                runspace.Close();
                stopSignal.Set();
                Task.WaitAll(pulseTasks);

                Assert.Empty(exceptions);
                Assert.Null(runspace.PulsePipeline);
            }
        }
    }
}

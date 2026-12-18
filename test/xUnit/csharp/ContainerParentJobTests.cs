// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Management.Automation;
using Xunit;

namespace PSTests.Parallel
{
    public class ContainerParentJobTests
    {
        [Theory]
        [InlineData(JobState.Completed, JobState.Completed, JobState.Completed)]
        [InlineData(JobState.Stopped, JobState.Completed, JobState.Stopped)]
        [InlineData(JobState.Completed, JobState.Stopped, JobState.Stopped)]
        [InlineData(JobState.Failed, JobState.Completed, JobState.Failed)]
        [InlineData(JobState.Stopped, JobState.Failed, JobState.Failed)]
        [InlineData(JobState.Failed, JobState.Stopped, JobState.Failed)]
        public void ParentFinishesOnlyAfterAllChildren(JobState firstState, JobState secondState, JobState expectedState)
        {
            using var parent = new ContainerParentJob("test");
            var first = new TestJob();
            var second = new TestJob();
            parent.AddChildJob(first);
            parent.AddChildJob(second);
            first.ChangeState(JobState.Running);
            second.ChangeState(JobState.Running);

            first.ChangeState(firstState);

            Assert.Equal(JobState.Running, parent.JobStateInfo.State);
            Assert.False(parent.Finished.WaitOne(0));

            second.ChangeState(secondState);

            Assert.Equal(expectedState, parent.JobStateInfo.State);
            Assert.True(parent.Finished.WaitOne(0));
            Assert.NotNull(parent.PSBeginTime);
            Assert.NotNull(parent.PSEndTime);
        }

        [Fact]
        public void ParentRemainsBlockedUntilEveryBlockedChildIsUnblocked()
        {
            using var parent = new ContainerParentJob("test");
            var first = new TestJob();
            var second = new TestJob();
            parent.AddChildJob(first);
            parent.AddChildJob(second);
            first.ChangeState(JobState.Running);
            second.ChangeState(JobState.Running);

            first.ChangeState(JobState.Blocked);
            second.ChangeState(JobState.Blocked);
            Assert.Equal(JobState.Blocked, parent.JobStateInfo.State);

            first.ChangeState(JobState.Running);
            Assert.Equal(JobState.Blocked, parent.JobStateInfo.State);

            second.ChangeState(JobState.Running);
            Assert.Equal(JobState.Running, parent.JobStateInfo.State);
        }

        [Theory]
        [InlineData(false, JobState.Suspended)]
        [InlineData(true, JobState.Suspended)]
        [InlineData(false, JobState.Suspending)]
        [InlineData(true, JobState.Suspending)]
        public void SuspensionAccountsForFinishedChildren(bool finishFirst, JobState suspensionState)
        {
            using var parent = new ContainerParentJob("test");
            var finishing = new TestJob();
            var suspending = new TestJob();
            parent.AddChildJob(finishing);
            parent.AddChildJob(suspending);
            finishing.ChangeState(JobState.Running);
            suspending.ChangeState(JobState.Running);

            if (finishFirst)
            {
                finishing.ChangeState(JobState.Completed);
            }
            else
            {
                suspending.ChangeState(suspensionState);
            }

            Assert.Equal(JobState.Running, parent.JobStateInfo.State);

            if (finishFirst)
            {
                suspending.ChangeState(suspensionState);
            }
            else
            {
                finishing.ChangeState(JobState.Completed);
            }

            Assert.Equal(suspensionState, parent.JobStateInfo.State);
            Assert.False(parent.Finished.WaitOne(0));

            suspending.ChangeState(JobState.Running);
            Assert.Equal(JobState.Running, parent.JobStateInfo.State);

            suspending.ChangeState(JobState.Completed);
            Assert.Equal(JobState.Completed, parent.JobStateInfo.State);
        }

        [Theory]
        [InlineData(1, false)]
        [InlineData(2, false)]
        [InlineData(1, true)]
        [InlineData(2, true)]
        public void LifecycleOperationsReachEveryChild(int childCount, bool asynchronous)
        {
            using var parent = new ContainerParentJob("test");
            var children = new List<TestJob>();
            for (int i = 0; i < childCount; i++)
            {
                var child = new TestJob();
                children.Add(child);
                parent.AddChildJob(child);
            }

            var completions = new List<string>();
            parent.StartJobCompleted += (_, e) => RecordCompletion("Start", e);
            parent.SuspendJobCompleted += (_, e) => RecordCompletion("Suspend", e);
            parent.ResumeJobCompleted += (_, e) => RecordCompletion("Resume", e);
            parent.UnblockJobCompleted += (_, e) => RecordCompletion("Unblock", e);
            parent.StopJobCompleted += (_, e) => RecordCompletion("Stop", e);

            if (asynchronous)
            {
                parent.StartJobAsync();
                Assert.Equal(JobState.Running, parent.JobStateInfo.State);
                parent.SuspendJobAsync(force: true, reason: "pause");
                Assert.Equal(JobState.Suspended, parent.JobStateInfo.State);
                parent.ResumeJobAsync();
            }
            else
            {
                parent.StartJob();
                Assert.Equal(JobState.Running, parent.JobStateInfo.State);
                parent.SuspendJob(force: true, reason: "pause");
                Assert.Equal(JobState.Suspended, parent.JobStateInfo.State);
                parent.ResumeJob();
            }

            Assert.Equal(JobState.Running, parent.JobStateInfo.State);
            foreach (TestJob child in children)
            {
                Assert.True(child.Force);
                Assert.Equal("pause", child.Reason);
                child.ChangeState(JobState.Blocked);
            }

            Assert.Equal(JobState.Blocked, parent.JobStateInfo.State);
            if (asynchronous)
            {
                parent.UnblockJobAsync();
                Assert.Equal(JobState.Running, parent.JobStateInfo.State);
                parent.StopJobAsync(force: true, reason: "shutdown");
            }
            else
            {
                parent.UnblockJob();
                Assert.Equal(JobState.Running, parent.JobStateInfo.State);
                parent.StopJob(force: true, reason: "shutdown");
            }

            Assert.Equal(JobState.Stopped, parent.JobStateInfo.State);
            Assert.True(parent.Finished.WaitOne(0));
            Assert.Empty(parent.ExecutionError);
            foreach (TestJob child in children)
            {
                Assert.Equal(new[] { "Start", "Suspend", "Resume", "Unblock", "Stop" }, child.Operations);
                Assert.All(child.AsyncOperations, value => Assert.Equal(asynchronous || childCount > 1, value));
                Assert.True(child.Force);
                Assert.Equal("shutdown", child.Reason);
            }

            Assert.Equal(asynchronous ? new[] { "Start", "Suspend", "Resume", "Unblock", "Stop" } : Array.Empty<string>(), completions);

            void RecordCompletion(string operation, AsyncCompletedEventArgs e)
            {
                Assert.Null(e.Error);
                Assert.False(e.Cancelled);
                completions.Add(operation);
            }
        }

        [Fact]
        public void StartFailureIsRetainedWithTheFailingChild()
        {
            using var parent = new ContainerParentJob("test");
            var failure = new InvalidOperationException("Cannot start child");
            var child = new TestJob { StartError = failure };
            parent.AddChildJob(child);

            parent.StartJob();

            ErrorRecord error = Assert.Single(parent.ExecutionError);
            Assert.Same(failure, error.Exception);
            Assert.Same(child, error.TargetObject);
            Assert.Equal("ContainerParentJobStartError", error.FullyQualifiedErrorId);
            Assert.Equal(ErrorCategory.InvalidResult, error.CategoryInfo.Category);
        }

        [Fact]
        public void AsyncStartWaitsForEveryChildAndPreservesFailures()
        {
            using var parent = new ContainerParentJob("test");
            var failure = new InvalidOperationException("Cannot start child");
            var first = new TestJob { DeferStart = true, StartError = failure };
            var second = new TestJob { DeferStart = true };
            parent.AddChildJob(first);
            parent.AddChildJob(second);
            int completions = 0;
            AsyncCompletedEventArgs completion = null;
            parent.StartJobCompleted += (_, e) =>
            {
                completions++;
                completion = e;
            };

            parent.StartJobAsync();
            Assert.Equal(0, completions);

            first.CompleteStart();
            Assert.Equal(0, completions);
            ErrorRecord error = Assert.Single(parent.ExecutionError);
            Assert.Same(failure, error.Exception);
            Assert.Same(first, error.TargetObject);
            Assert.Equal("ContainerParentJobStartAsyncError", error.FullyQualifiedErrorId);

            second.CompleteStart();
            Assert.Equal(1, completions);
            Assert.NotNull(completion);
            Assert.Null(completion.Error);
            Assert.Equal(JobState.Running, parent.JobStateInfo.State);

            // A late duplicate child notification must not complete the parent again.
            second.NotifyStartCompleted();
            Assert.Equal(1, completions);
            Assert.Single(parent.ExecutionError);
        }

        [Fact]
        public void CompletedParentHasDataUntilChildOutputIsDrained()
        {
            using var parent = new ContainerParentJob("test");
            var first = new TestJob();
            var second = new TestJob();
            parent.AddChildJob(first);
            parent.AddChildJob(second);
            first.Output.Add(PSObject.AsPSObject("result"));
            first.ChangeState(JobState.Completed);
            second.ChangeState(JobState.Completed);

            Assert.True(parent.HasMoreData);
            Assert.Equal("result", Assert.Single(first.Output.ReadAll()).BaseObject);
            Assert.False(parent.HasMoreData);
        }

        private sealed class TestJob : Job2
        {
            public override bool HasMoreData => Output.Count > 0;

            public override string Location => "test";

            public override string StatusMessage => string.Empty;

            internal List<string> Operations { get; } = new List<string>();

            internal List<bool> AsyncOperations { get; } = new List<bool>();

            internal bool Force { get; private set; }

            internal string Reason { get; private set; }

            internal bool DeferStart { get; set; }

            internal Exception StartError { get; set; }

            public override void StartJob()
            {
                RecordOperation("Start", false);
                if (StartError != null)
                {
                    throw StartError;
                }

                ChangeState(JobState.Running);
            }

            public override void StartJobAsync()
            {
                RecordOperation("Start", true);
                if (!DeferStart)
                {
                    CompleteStart();
                }
            }

            public override void SuspendJob() => CompleteOperation("Suspend", JobState.Suspended, false, OnSuspendJobCompleted);

            public override void SuspendJobAsync() => CompleteOperation("Suspend", JobState.Suspended, true, OnSuspendJobCompleted);

            public override void SuspendJob(bool force, string reason)
            {
                Force = force;
                Reason = reason;
                SuspendJob();
            }

            public override void SuspendJobAsync(bool force, string reason)
            {
                Force = force;
                Reason = reason;
                SuspendJobAsync();
            }

            public override void ResumeJob() => CompleteOperation("Resume", JobState.Running, false, OnResumeJobCompleted);

            public override void ResumeJobAsync() => CompleteOperation("Resume", JobState.Running, true, OnResumeJobCompleted);

            public override void UnblockJob() => CompleteOperation("Unblock", JobState.Running, false, OnUnblockJobCompleted);

            public override void UnblockJobAsync() => CompleteOperation("Unblock", JobState.Running, true, OnUnblockJobCompleted);

            public override void StopJob() => CompleteOperation("Stop", JobState.Stopped, false, OnStopJobCompleted);

            public override void StopJobAsync() => CompleteOperation("Stop", JobState.Stopped, true, OnStopJobCompleted);

            public override void StopJob(bool force, string reason)
            {
                Force = force;
                Reason = reason;
                StopJob();
            }

            public override void StopJobAsync(bool force, string reason)
            {
                Force = force;
                Reason = reason;
                StopJobAsync();
            }

            internal void ChangeState(JobState state) => SetJobState(state, null);

            internal void CompleteStart()
            {
                ChangeState(StartError == null ? JobState.Running : JobState.Failed);
                NotifyStartCompleted();
            }

            internal void NotifyStartCompleted() => OnStartJobCompleted(new AsyncCompletedEventArgs(StartError, false, null));

            private void CompleteOperation(string operation, JobState state, bool asynchronous, Action<AsyncCompletedEventArgs> notify)
            {
                RecordOperation(operation, asynchronous);
                ChangeState(state);
                if (asynchronous)
                {
                    notify(new AsyncCompletedEventArgs(null, false, null));
                }
            }

            private void RecordOperation(string operation, bool asynchronous)
            {
                Operations.Add(operation);
                AsyncOperations.Add(asynchronous);
            }
        }
    }
}

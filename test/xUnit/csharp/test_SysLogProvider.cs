// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

#if UNIX

using System.Management.Automation;
using System.Management.Automation.Internal;
using System.Management.Automation.Tracing;
using Xunit;

namespace PSTests.Parallel
{
    public static class SysLogProviderTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public static void TestAnalyticEventIsLoggedOnlyWhenChannelIsEnabled(bool analyticEnabled)
        {
            PSChannel channels = analyticEnabled ? PSChannel.Operational | PSChannel.Analytic : PSChannel.Operational;
            var provider = new SysLogProvider("powershell-tests", PSLevel.Informational, PSSysLogProvider.DefaultKeywords, channels);

            bool shouldLog = provider.ShouldLog(PSLevel.Informational, PSKeyword.Cmdlets | PSKeyword.UseAlwaysAnalytic, PSChannel.Analytic);

            Assert.Equal(analyticEnabled, shouldLog);
        }

        [Fact]
        public static void TestCommandLifecycleEventDoesNotBuildLogContextByDefault()
        {
            bool logContextBuilt = false;
            var provider = new PSSysLogProvider();

            // The Analytic channel is off by default, so the event is never written and the expensive log context isn't needed.
            provider.LogCommandLifecycleEvent(
                () =>
                {
                    logContextBuilt = true;
                    return new LogContext();
                },
                CommandState.Started);

            Assert.False(logContextBuilt);
        }
    }
}

#endif

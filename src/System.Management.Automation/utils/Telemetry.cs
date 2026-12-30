// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace Microsoft.PowerShell.Telemetry
{
    /// <summary>
    /// Compatibility stub for the former Application Insights telemetry surface.
    /// This build never collects, stores, or transmits telemetry.
    /// </summary>
    public static class ApplicationInsightsTelemetry
    {
        /// <summary>
        /// Gets a value indicating whether telemetry can be sent.
        /// Always <see langword="false"/> because telemetry has been removed.
        /// </summary>
        public static bool CanSendTelemetry => false;
    }
}

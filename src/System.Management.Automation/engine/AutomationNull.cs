// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

namespace System.Management.Automation
{
    /// <summary>
    /// This is a singleton object that is used to indicate a void return result.
    /// </summary>
    /// <remarks>
    /// It's a singleton class. Sealed to prevent subclassing. Any operation that
    /// returns no actual value should return this object AutomationNull.Value.
    /// Anything that evaluates a PowerShell expression should be prepared to deal
    /// with receiving this result and discarding it. When received in an
    /// evaluation where a value is required, it should be replaced with null.
    /// </remarks>
    public sealed class AutomationNull : PSObject
    {
        private AutomationNull()
        {
        }

        /// <summary>
        /// Returns the singleton instance of this object.
        /// </summary>
        public static AutomationNull Value { get; } = new AutomationNull();
    }
}

namespace System.Management.Automation.Internal
{
    /// <summary>
    /// This type exists for backwards compatibility. Use
    /// <see cref="System.Management.Automation.AutomationNull"/> instead.
    /// </summary>
    [Hidden]
    public static class AutomationNull
    {
        /// <summary>
        /// Returns the singleton instance of this object.
        /// </summary>
        public static PSObject Value => System.Management.Automation.AutomationNull.Value;
    }
}

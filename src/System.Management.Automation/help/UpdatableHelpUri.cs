// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Diagnostics;
using System.Globalization;

namespace System.Management.Automation.Help
{
    /// <summary>
    /// This class represents a help system URI.
    /// </summary>
    internal class UpdatableHelpUri
    {
        /// <summary>
        /// Class constructor.
        /// </summary>
        /// <param name="moduleName">Module name.</param>
        /// <param name="moduleGuid">Module guid.</param>
        /// <param name="culture">UI culture.</param>
        /// <param name="resolvedUri">Resolved URI.</param>
        /// <param name="useDefaultCredentials">Whether default credentials may be sent to <paramref name="resolvedUri"/>.</param>
        internal UpdatableHelpUri(string moduleName, Guid moduleGuid, CultureInfo culture, string resolvedUri, bool useDefaultCredentials = true)
        {
            Debug.Assert(!string.IsNullOrEmpty(moduleName));
            Debug.Assert(!string.IsNullOrEmpty(resolvedUri));

            ModuleName = moduleName;
            ModuleGuid = moduleGuid;
            Culture = culture;
            ResolvedUri = resolvedUri;
            UseDefaultCredentials = useDefaultCredentials;
        }

        /// <summary>
        /// Module name.
        /// </summary>
        internal string ModuleName { get; }

        /// <summary>
        /// Module GUID.
        /// </summary>
        internal Guid ModuleGuid { get; }

        /// <summary>
        /// UI Culture.
        /// </summary>
        internal CultureInfo Culture { get; }

        /// <summary>
        /// Resolved URI.
        /// </summary>
        internal string ResolvedUri { get; }

        /// <summary>
        /// Gets a value indicating whether default credentials may be sent when requesting <see cref="ResolvedUri"/>.
        /// </summary>
        internal bool UseDefaultCredentials { get; }
    }
}

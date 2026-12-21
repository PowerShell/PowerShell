// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System;
using System.Management.Automation;
using System.Management.Automation.Internal;
using Microsoft.PowerShell.Commands.Internal.Format;

namespace System.Management.Automation.Runspaces
{
    /// <summary>
    /// Aligns localized help detail labels by display width rather than by the
    /// padding embedded in the localized resource strings.
    /// </summary>
    internal static class HelpDisplayLabel
    {
        private static readonly DisplayCells s_displayCells = new DisplayCells();

        internal static string Align(string label)
        {
            string[] labels =
            {
                HelpDisplayStrings.ParameterRequired,
                HelpDisplayStrings.ParameterPosition,
                HelpDisplayStrings.ParameterDefaultValue,
                HelpDisplayStrings.AcceptsPipelineInput,
                HelpDisplayStrings.AcceptsWildCardCharacters,
                HelpDisplayStrings.ParameterAliases,
                HelpDisplayStrings.ParameterIsDynamic,
                HelpDisplayStrings.ParameterSetName,
            };

            label = label.TrimEnd();
            int maxWidth = 0;
            foreach (string localizedLabel in labels)
            {
                int width = s_displayCells.Length(localizedLabel.TrimEnd());
                if (width > maxWidth)
                {
                    maxWidth = width;
                }
            }

            // Keep the two trailing spaces used by the English labels.
            int padding = maxWidth + 2 - s_displayCells.Length(label);
            return label + StringUtil.Padding(Math.Max(1, padding));
        }
    }
}

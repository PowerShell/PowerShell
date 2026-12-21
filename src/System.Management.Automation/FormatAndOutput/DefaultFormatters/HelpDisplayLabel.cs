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
    /// Rebuild format data after changing the current UI culture.
    /// </summary>
    internal sealed class HelpDisplayLabel
    {
        private readonly DisplayCells _displayCells = new DisplayCells();
        private readonly int _targetWidth;

        internal HelpDisplayLabel()
        {
            // Keep this list in sync with all parameter-detail labels rendered by
            // the HelpV3 and MAML help format views.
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

            int maxWidth = 0;
            foreach (string localizedLabel in labels)
            {
                int width = _displayCells.Length(localizedLabel?.TrimEnd() ?? string.Empty);
                if (width > maxWidth)
                {
                    maxWidth = width;
                }
            }

            // The conditional true/false bindings use custom controls that render
            // the literal value instead of their expression input, so the padding
            // ends immediately before the value. Keep the two spaces used by the
            // English labels.
            _targetWidth = maxWidth + 2;
        }

        internal string Align(string label)
        {
            if (label is null)
            {
                return string.Empty;
            }

            label = label.TrimEnd();
            int padding = _targetWidth - _displayCells.Length(label);
            // Do not truncate a label that is wider than the shared column;
            // it still needs at least one separating space.
            return label + StringUtil.Padding(Math.Max(1, padding));
        }
    }
}

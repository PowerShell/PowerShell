// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using System.Collections;
using System.Management.Automation;
using System.Management.Automation.Internal;
using System.Text;
using System.Xml;

using Microsoft.PowerShell.Commands.Internal.Format;

namespace Microsoft.PowerShell.Commands
{
    /// <summary>
    /// WriteHost cmdlet.
    /// </summary>
    [Cmdlet(VerbsCommunications.Write, "Host", HelpUri = "https://go.microsoft.com/fwlink/?LinkID=2097137", RemotingCapability = RemotingCapability.None)]
    public sealed class WriteHostCommand : ConsoleColorCmdlet
    {
        /// <summary>
        /// Object to be output.
        /// </summary>
        [Parameter(Position = 0, ValueFromRemainingArguments = true, ValueFromPipeline = true)]
        [Alias("Msg", "Message")]
        public object Object { get; set; }

        /// <summary>
        /// False to add a newline to the end of the output string, true if not.
        /// </summary>
        [Parameter]
        public SwitchParameter NoNewline
        {
            get
            {
                return _notAppendNewline;
            }

            set
            {
                _notAppendNewline = value;
            }
        }

        /// <summary>
        /// Gets and sets the separator to print between objects.
        /// </summary>
        /// <value></value>
        [Parameter]
        public object Separator { get; set; } = " ";

        //
        // Cmdlet Overrides
        //
        private string ProcessObject(object o)
        {
            if (o != null)
            {
                if (o is string s)
                {
                    // strings are IEnumerable, so we special case them
                    if (s.Length > 0)
                    {
                        return s;
                    }
                }
                else if (o is XmlNode xmlNode)
                {
                    return xmlNode.Name;
                }
                else if (o is IEnumerable enumerable)
                {
                    // unroll enumerables, including arrays.

                    bool printSeparator = false;
                    StringBuilder result = new();

                    foreach (object element in enumerable)
                    {
                        if (printSeparator && Separator != null)
                        {
                            result.Append(Separator.ToString());
                        }

                        result.Append(ProcessObject(element));
                        printSeparator = true;
                    }

                    return result.ToString();
                }
                else
                {
                    s = o.ToString();

                    if (s.Length > 0)
                    {
                        return s;
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// Outputs the object to the host console, with optional newline.
        /// </summary>
        protected override void ProcessRecord()
        {
            string result = ProcessObject(Object) ?? string.Empty;

            HostInformationMessage informationMessage = new();
            informationMessage.Message = result;
            informationMessage.NoNewLine = NoNewline.IsPresent;

            try
            {
                informationMessage.ForegroundColor = ForegroundColor;
                informationMessage.BackgroundColor = BackgroundColor;
            }
            catch (System.Management.Automation.Host.HostException)
            {
                // Expected if the host is not interactive, or doesn't have Foreground / Background
                // colours.
            }

            if (_noLastNewline)
            {
                FlushPendingInformation(noNewLine: false);
                informationMessage.NoNewLine = true;
                _pendingInformationMessage = informationMessage;
                return;
            }

            this.WriteInformation(informationMessage, s_pshostTags);
        }

        private bool _notAppendNewline = false;

        /// <summary>
        /// True to write a newline between objects but not after the last one.
        /// </summary>
        [Parameter]
        public SwitchParameter NoLastNewline
        {
            get
            {
                return _noLastNewline;
            }

            set
            {
                _noLastNewline = value;
            }
        }

        private bool _noLastNewline = false;

        private HostInformationMessage _pendingInformationMessage;

        private static readonly string[] s_pshostTags = ["PSHOST"];

        /// <summary>
        /// Validates parameter combinations.
        /// </summary>
        protected override void BeginProcessing()
        {
            if (NoNewline.IsPresent && NoLastNewline.IsPresent)
            {
                ErrorRecord errorRecord = new(
                    new ParameterBindingException(
                        StringUtil.Format(FormatAndOut_out_xxx.MutuallyExclusiveNewlineParameters)),
                    "MutuallyExclusiveNewlineParameters",
                    ErrorCategory.InvalidArgument,
                    this);
                ThrowTerminatingError(errorRecord);
            }

            base.BeginProcessing();
        }

        /// <summary>
        /// Writes any held-back message when the pipeline finishes.
        /// </summary>
        protected override void EndProcessing()
        {
            FlushPendingInformation(noNewLine: true);
        }

        private void FlushPendingInformation(bool noNewLine)
        {
            if (_pendingInformationMessage is not null)
            {
                _pendingInformationMessage.NoNewLine = noNewLine;
                WriteInformation(_pendingInformationMessage, s_pshostTags);
                _pendingInformationMessage = null;
            }
        }
    }
}

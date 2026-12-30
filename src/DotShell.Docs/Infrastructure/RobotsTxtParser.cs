// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Docs.Abstractions;

namespace DotShell.Docs.Infrastructure;

public sealed class RobotsTxtParser : IRobotsTxtParser
{
    public IRobotsTxtRules Parse(string content)
    {
        return new RobotsTxtRules(content ?? string.Empty);
    }

    private sealed class RobotsTxtRules : IRobotsTxtRules
    {
        private readonly List<Rule> _rules = new();

        public RobotsTxtRules(string content)
        {
            bool applies = false;
            foreach (string raw in content.Split('\n'))
            {
                string line = raw.Trim();
                int comment = line.IndexOf('#');
                if (comment >= 0)
                {
                    line = line[..comment].Trim();
                }

                if (line.Length == 0)
                {
                    continue;
                }

                int colon = line.IndexOf(':');
                if (colon <= 0)
                {
                    continue;
                }

                string key = line[..colon].Trim();
                string value = line[(colon + 1)..].Trim();
                if (key.Equals("User-agent", StringComparison.OrdinalIgnoreCase))
                {
                    applies = value == "*"
                        || value.Equals("DotShell", StringComparison.OrdinalIgnoreCase)
                        || value.Equals("DotShell-DocsScraper", StringComparison.OrdinalIgnoreCase);
                    continue;
                }

                if (!applies)
                {
                    continue;
                }

                if (key.Equals("Disallow", StringComparison.OrdinalIgnoreCase))
                {
                    _rules.Add(new Rule(value, Allow: false));
                }
                else if (key.Equals("Allow", StringComparison.OrdinalIgnoreCase))
                {
                    _rules.Add(new Rule(value, Allow: true));
                }
            }
        }

        public bool IsAllowed(Uri uri)
        {
            string path = uri.AbsolutePath;
            Rule? match = null;
            foreach (Rule rule in _rules)
            {
                if (rule.Prefix.Length == 0)
                {
                    continue;
                }

                if (path.StartsWith(rule.Prefix, StringComparison.Ordinal)
                    && (match is null || rule.Prefix.Length >= match.Prefix.Length))
                {
                    match = rule;
                }
            }

            return match is null || match.Allow;
        }

        private sealed record Rule(string Prefix, bool Allow);
    }
}

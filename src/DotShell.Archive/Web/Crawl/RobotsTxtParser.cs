// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

using DotShell.Archive.Abstractions;
using DotShell.Archive.Models;

namespace DotShell.Archive.Web.Crawl;

public sealed class RobotsTxtParser : IRobotsTxtParser
{
    public RobotsTxtRules Parse(string content, string userAgent)
    {
        var rules = new RobotsTxtRules();
        bool applies = false;
        bool sawAgent = false;
        string agentToken = userAgent.Split('/', ' ')[0];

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
                if (sawAgent && applies && rules.Allow.Count + rules.Disallow.Count > 0)
                {
                    // Keep collecting; multiple groups can apply.
                }

                sawAgent = true;
                applies = value == "*"
                    || agentToken.Contains(value, StringComparison.OrdinalIgnoreCase)
                    || value.Contains(agentToken, StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (!applies)
            {
                continue;
            }

            if (key.Equals("Allow", StringComparison.OrdinalIgnoreCase) && value.Length > 0)
            {
                rules.Allow.Add(value);
            }
            else if (key.Equals("Disallow", StringComparison.OrdinalIgnoreCase) && value.Length > 0)
            {
                rules.Disallow.Add(value);
            }
        }

        return rules;
    }

    public bool IsAllowed(RobotsTxtRules rules, Uri url)
    {
        string path = string.IsNullOrEmpty(url.PathAndQuery) ? "/" : url.PathAndQuery;
        int bestAllow = LongestMatch(rules.Allow, path);
        int bestDisallow = LongestMatch(rules.Disallow, path);
        if (bestAllow < 0 && bestDisallow < 0)
        {
            return true;
        }

        return bestAllow >= bestDisallow;
    }

    private static int LongestMatch(IEnumerable<string> patterns, string path)
    {
        int best = -1;
        foreach (string pattern in patterns)
        {
            if (path.StartsWith(pattern, StringComparison.Ordinal) && pattern.Length > best)
            {
                best = pattern.Length;
            }
        }

        return best;
    }
}

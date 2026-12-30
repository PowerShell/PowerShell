// Copyright (c) Dot Shell contributors.
// Licensed under the MIT License.

namespace DotShell.Nix.Runtime;

/// <summary>Tracks exported environment changes made by Enter-DotEnv.</summary>
public sealed class DotEnvironmentStack
{
    private readonly Stack<Dictionary<string, string?>> _frames = new();

    public void Enter(IReadOnlyDictionary<string, string> variables)
    {
        var previous = new Dictionary<string, string?>(StringComparer.Ordinal);
        try
        {
            foreach (var pair in variables)
            {
                previous[pair.Key] = Environment.GetEnvironmentVariable(pair.Key);
                Environment.SetEnvironmentVariable(pair.Key, pair.Value);
            }
        }
        catch
        {
            Restore(previous);
            throw;
        }

        _frames.Push(previous);
    }

    public bool Exit()
    {
        if (_frames.Count == 0)
        {
            return false;
        }

        Restore(_frames.Peek());
        _frames.Pop();
        return true;
    }

    private static void Restore(Dictionary<string, string?> previous)
    {
        foreach (var pair in previous)
        {
            Environment.SetEnvironmentVariable(pair.Key, pair.Value);
        }
    }
}

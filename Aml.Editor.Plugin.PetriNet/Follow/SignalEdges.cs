// When a signal "comes": a switch (true/false) when it turns true; a counter (a whole number such
// as PartsProduced) once per step up. The first value seen only sets where it starts, a counter
// that falls (reset) counts on from there, and a value removed starts it anew. A counter that
// jumps fires at most MaxSteps at once. Other numbers fire nothing and say why.

using System.Globalization;

namespace Aml.Editor.Plugin.PetriNet.Follow;

/// <summary>How often a signal came with its new value; Capped when a jump was cut; Note when the value is no signal.</summary>
public readonly record struct SignalStep(int Steps, bool Capped, string? Note);

public sealed class SignalEdges
{
    public const int MaxSteps = 50;
    private readonly Dictionary<string, long?> _last = new();

    /// <summary>The new value of the signal <paramref name="key"/>, and how often it came by it.</summary>
    public SignalStep Take(string key, string? value)
    {
        var (number, note) = Read(value);
        _last.TryGetValue(key, out var before);
        _last[key] = number;
        if (number is not { } now || before is not { } then || now <= then) return new SignalStep(0, false, note);
        var steps = now - then;
        return new SignalStep((int)Math.Min(steps, MaxSteps), steps > MaxSteps, null);
    }

    /// <summary>Forgets every signal, as when following starts again.</summary>
    public void Clear() => _last.Clear();

    private static (long? Number, string? Note) Read(string? value)
    {
        // An emptied value is none: it starts the signal anew, as a removed one does.
        if (string.IsNullOrWhiteSpace(value)) return (null, null);
        var text = value.Trim();
        if (text.Equals("true", StringComparison.OrdinalIgnoreCase)) return (1, null);
        if (text.Equals("false", StringComparison.OrdinalIgnoreCase)) return (0, null);
        if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var whole)) return (whole, null);
        return (null, $"'{text}' is no switch (true/false) and no counter (a whole number)");
    }
}

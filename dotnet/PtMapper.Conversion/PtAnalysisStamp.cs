namespace PtMapper.Conversion;

/// <summary>
/// What an analysis found about a net, in the form it is written into a
/// document as an AnalysisResult attribute of the PT_Net element.
///
/// The verdicts are strings, not booleans, because "unknown" is a real answer
/// after a partial search. The net fingerprint is not part of the record: the
/// writer computes it from the net it is given.
/// </summary>
/// <param name="NetClasses">The class names of the net (PT22), empty if it is in none.</param>
/// <param name="Bounded">"true", "false" or "unknown".</param>
/// <param name="Bound">Most tokens any place holds; written only when Bounded is "true".</param>
/// <param name="Live">"true", "false" or "unknown".</param>
/// <param name="DeadlockFree">"true", "false" or "unknown".</param>
/// <param name="Sound">"true", "false" or "unknown" for a workflow net, null for any other net.</param>
/// <param name="ProvenBy">Which verdicts rest on a theorem, null or empty if none.</param>
/// <param name="Markings">How many markings the search found.</param>
/// <param name="SearchComplete">Whether the search covered the whole state space.</param>
/// <param name="Limits">The limits the search ran under, for example "20000 markings, 2000 ms".</param>
/// <param name="AnalysedAt">When, in UTC; a value of unspecified kind is taken as UTC.</param>
/// <param name="AnalysedBy">The tool and core versions.</param>
public sealed record PtAnalysisStamp(
    IReadOnlyList<string> NetClasses,
    string Bounded,
    int? Bound,
    string Live,
    string DeadlockFree,
    string? Sound,
    string? ProvenBy,
    int Markings,
    bool SearchComplete,
    string Limits,
    DateTime AnalysedAt,
    string AnalysedBy)
{
    /// <summary>The layout version of the container, kept in its CAEX Version.</summary>
    public const string LayoutVersion = "1";

    internal static bool IsVerdict(string? value) => value is "true" or "false" or "unknown";

    internal void Validate()
    {
        ArgumentNullException.ThrowIfNull(NetClasses);
        void Check(string name, string? value, bool optional = false)
        {
            if (value == null && optional) return;
            if (!IsVerdict(value))
                throw new ArgumentException($"{name} is '{value}', and has to be 'true', 'false' or 'unknown'.", nameof(PtAnalysisStamp));
        }
        Check(nameof(Bounded), Bounded);
        Check(nameof(Live), Live);
        Check(nameof(DeadlockFree), DeadlockFree);
        Check(nameof(Sound), Sound, optional: true);
        if (Bound is < 0) throw new ArgumentException("Bound is negative.", nameof(PtAnalysisStamp));
        if (Markings < 0) throw new ArgumentException("Markings is negative.", nameof(PtAnalysisStamp));
        ArgumentNullException.ThrowIfNull(Limits);
        ArgumentNullException.ThrowIfNull(AnalysedBy);
    }
}

/// <summary>Whether a document's net carries an analysis result, and if it still fits.</summary>
public enum PtStampState
{
    /// <summary>No result of ours on the net.</summary>
    None,

    /// <summary>The fingerprint stored matches the net.</summary>
    Current,

    /// <summary>A result is there, but the net is not the one it describes.</summary>
    OutOfDate,
}

/// <summary>
/// Builds the stamp from what the analysis core decided. The core says true, false or null for a verdict;
/// the stamp says "true", "false" or "unknown". One place for this, used by ptmap and by the plugin.
/// </summary>
public static class PtAnalysisStampFactory
{
    public static string Verdict(bool? value) => value switch { true => "true", false => "false", _ => "unknown" };

    /// <summary>The limits as text: "20000 markings, 2000 ms", or "20000 markings, no time limit".</summary>
    public static string LimitsText(int markings, int? milliseconds) =>
        milliseconds is { } ms ? $"{markings} markings, {ms} ms" : $"{markings} markings, no time limit";

    public static PtAnalysisStamp Create(
        IReadOnlyList<string> classes, bool? bounded, int? bound, bool? live, bool? deadlockFree, bool? sound, bool isWorkflow,
        IReadOnlyDictionary<string, string> proof, int markings, bool searchComplete, string limits, DateTime analysedAt, string analysedBy)
    {
        // "; " between verdicts: a proof by reduction names its rules with commas ("reduction: FSP x3, ELP x1").
        var proven = string.Join("; ", proof.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}: {p.Value}"));
        return new PtAnalysisStamp(classes, Verdict(bounded), bounded == true ? bound : null, Verdict(live), Verdict(deadlockFree),
            isWorkflow ? Verdict(sound) : null, proven.Length > 0 ? proven : null, markings, searchComplete, limits, analysedAt, analysedBy);
    }
}

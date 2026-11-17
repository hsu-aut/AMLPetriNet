using System.Text.Json;
using PtMapper.Conversion;

namespace Aml.Editor.Plugin.PetriNet;

/// <summary>
/// What the page says an analysis found, as the host reads it: the class, the verdicts, how many markings and with which
/// limits. It is the summary of PetriNet.js (`findings.summary`) and nothing else; the host turns it into the analysis
/// result of the document.
/// </summary>
public sealed record AnalysisSummary(
    IReadOnlyList<string> Classes, bool IsWorkflow, bool? Bounded, int? Bound, bool? Live, bool? DeadlockFree, bool? Sound,
    IReadOnlyDictionary<string, string> Proof, int Markings, bool Complete, int LimitMarkings, int? LimitMilliseconds, string? Core = null)
{
    /// <summary>Reads the summary the page sent. Null where it is missing or not what the page promises.</summary>
    public static AnalysisSummary? Parse(JsonElement? summary)
    {
        if (summary is not { ValueKind: JsonValueKind.Object } s) return null;
        if (!s.TryGetProperty("verdicts", out var v) || v.ValueKind != JsonValueKind.Object) return null;
        if (!s.TryGetProperty("markings", out var markings) || markings.ValueKind != JsonValueKind.Number) return null;
        if (!s.TryGetProperty("complete", out var complete) || complete.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return null;
        if (!s.TryGetProperty("limits", out var limits) || limits.ValueKind != JsonValueKind.Object) return null;
        if (!limits.TryGetProperty("markings", out var limitMarkings) || limitMarkings.ValueKind != JsonValueKind.Number) return null;

        bool? Flag(JsonElement parent, string name) =>
            parent.TryGetProperty(name, out var value) ? value.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null } : null;
        int? Number(JsonElement parent, string name) =>
            parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n) ? n : null;

        var classes = s.TryGetProperty("classes", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Where(c => c.ValueKind == JsonValueKind.String).Select(c => c.GetString()!).ToList()
            : new List<string>();
        var proof = new Dictionary<string, string>();
        if (v.TryGetProperty("proof", out var proofs) && proofs.ValueKind == JsonValueKind.Object)
            foreach (var entry in proofs.EnumerateObject())
                if (entry.Value.ValueKind == JsonValueKind.String) proof[entry.Name] = entry.Value.GetString()!;

        var workflow = s.TryGetProperty("workflow", out var w) && w.ValueKind == JsonValueKind.Object;
        return new AnalysisSummary(classes, workflow, Flag(v, "bounded"), Number(v, "bound"), Flag(v, "live"), Flag(v, "deadlockFree"),
            Flag(v, "sound"), proof, markings.GetInt32(), complete.GetBoolean(), limitMarkings.GetInt32(), Number(limits, "milliseconds"),
            s.TryGetProperty("core", out var core) && core.ValueKind == JsonValueKind.String ? core.GetString() : null);
    }

    public PtAnalysisStamp ToStamp(DateTime analysedAt, string analysedBy) =>
        PtAnalysisStampFactory.Create(Classes, Bounded, Bound, Live, DeadlockFree, IsWorkflow ? Sound : null, IsWorkflow, Proof, Markings, Complete,
            PtAnalysisStampFactory.LimitsText(LimitMarkings, LimitMilliseconds), analysedAt, analysedBy);

    /// <summary>The result in a few words, for the status line.</summary>
    public string Describe()
    {
        var parts = new List<string>
        {
            Bounded switch { true => Bound is { } b ? $"bounded ({b})" : "bounded", false => "not bounded", _ => "boundedness not decided" },
            Live switch { true => "live", false => "not live", _ => "liveness not decided" },
            DeadlockFree switch { true => "no deadlock", false => "deadlock found", _ => "deadlocks not decided" },
        };
        if (IsWorkflow) parts.Add(Sound switch { true => "sound workflow net", false => "not sound", _ => "soundness not decided" });
        return string.Join(", ", parts) + $"; {Markings} markings, " + (Complete ? "complete" : "search incomplete");
    }
}

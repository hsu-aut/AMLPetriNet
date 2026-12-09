using System.Text.Json.Serialization;

namespace Aml.Editor.Plugin.PetriNet.Bridge;

/// <summary>
/// Messages received from the embedded modeler. Mirrors what
/// web/src/bridge.js posts. The payload is PNML text rather than a JSON
/// document, which is the one real difference to the FPD plugin's bridge.
/// </summary>
public class JsToHostMessage
{
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("message")] public string? Message { get; set; }
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("url")] public string? Url { get; set; }
    [JsonPropertyName("level")] public string? Level { get; set; }

    /// <summary>PNML document for "changed" and "imported" messages.</summary>
    [JsonPropertyName("pnml")] public string? Pnml { get; set; }

    /// <summary>The net as LaTeX, for "tex" messages.</summary>
    [JsonPropertyName("tex")] public string? Tex { get; set; }

    /// <summary>The diagram as a picture, for "svg" messages.</summary>
    [JsonPropertyName("svg")] public string? Svg { get; set; }

    /// <summary>Whether a simulation is running, for "simulation" messages.</summary>
    [JsonPropertyName("active")] public bool? Active { get; set; }

    /// <summary>The transitions that fired, for "fired" messages.</summary>
    [JsonPropertyName("ids")] public string[]? Ids { get; set; }

    /// <summary>How many elements are selected, for "selected" messages.</summary>
    [JsonPropertyName("count")] public int? Count { get; set; }

    /// <summary>
    /// Why a start was refused or a run ended by itself, for "simulation"
    /// messages, or why a net could not be analysed, for "analysed" ones.
    /// </summary>
    [JsonPropertyName("problem")] public string? Problem { get; set; }

    /// <summary>What an analysis computed, for "analysed" messages.</summary>
    [JsonPropertyName("errors")] public int? Errors { get; set; }
    [JsonPropertyName("warnings")] public int? Warnings { get; set; }
    [JsonPropertyName("information")] public int? Information { get; set; }

    /// <summary>For "analysed" messages asked for with a summary: what the analysis says about the net, as data. Null where it ended without an answer.</summary>
    [JsonPropertyName("summary")] public System.Text.Json.JsonElement? Summary { get; set; }

    /// <summary>The classic example nets, for "examples" messages.</summary>
    [JsonPropertyName("examples")] public ExampleNet[]? Examples { get; set; }

    /// <summary>True for the answer to an analysis asked for with a summary, whether it brought one or not.</summary>
    [JsonPropertyName("forResult")] public bool? ForResult { get; set; }

    // "followed": what the run made of a signal of the plant.
    [JsonPropertyName("transition")] public string? Transition { get; set; }
    [JsonPropertyName("signal")] public string? Signal { get; set; }
    [JsonPropertyName("fired")] public int? Fired { get; set; }
    [JsonPropertyName("refused")] public int? Refused { get; set; }
    [JsonPropertyName("reason")] public string? Reason { get; set; }
    [JsonPropertyName("notRunning")] public bool? NotRunning { get; set; }
    [JsonPropertyName("missing")] public int? Missing { get; set; }
    [JsonPropertyName("settledBefore")] public SettledStep[]? SettledBefore { get; set; }
    [JsonPropertyName("settled")] public SettledStep[]? Settled { get; set; }
    [JsonPropertyName("settledCapped")] public bool? SettledCapped { get; set; }
    [JsonPropertyName("session")] public int? Session { get; set; }
    [JsonPropertyName("restart")] public bool? Restart { get; set; }
}

/// <summary>A transition that followed no signal and fired by itself while following, with how often.</summary>
public sealed class SettledStep
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("count")] public int Count { get; set; }
}

/// <summary>One of the classic nets the page offers: what to show in a menu, and the PNML to import.</summary>
public sealed class ExampleNet
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("group")] public string Group { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("pnml")] public string Pnml { get; set; } = "";
}

/// <summary>Type tags on the wire, kept as constants rather than loose strings.</summary>
public static class JsMessageType
{
    // modeler -> host
    public const string Ready = "ready";
    public const string Imported = "imported";
    public const string Changed = "changed";
    public const string Error = "error";
    public const string Log = "log";
    public const string Svg = "svg";
    public const string Tex = "tex";
    public const string Simulation = "simulation";
    public const string Selected = "selected";
    public const string Fired = "fired";
    public const string Analysed = "analysed";
    public const string Examples = "examples";
    public const string Followed = "followed";
    public const string MarkingSet = "markingSet";

    // host -> modeler
    public const string ImportPnml = "importPNML";
    public const string RequestExport = "requestExport";
    public const string RequestSvg = "requestSvg";
    public const string RequestTex = "requestTex";
    public const string SetTheme = "setTheme";
    public const string SelectElement = "selectElement";
    public const string HostFindings = "hostFindings";
    public const string Simulate = "simulate";
    public const string Analyse = "analyse";
    public const string Show = "show";
    public const string PlantEvent = "plantEvent";
    public const string SetMarking = "setMarking";
}

/// <summary>
/// Following the plant: a signal bound to a transition came <c>count</c> times. The page fires the
/// transition in the run as often as the net allows and answers with one "followed".
/// </summary>
public static class PlantEventMessage
{
    public static object Create(string transition, int count, string signal, int session = 0, IReadOnlyList<string>? silent = null, bool force = false) =>
        new { type = JsMessageType.PlantEvent, transition, count, signal, session, silent = silent ?? Array.Empty<string>(), force };
}

/// <summary>
/// Following the marking: the tokens of places, as the plant publishes them. The page sets them in the
/// run (places it does not know are named in the answer, "markingSet", whose <c>ids</c> they are).
/// </summary>
public static class SetMarkingMessage
{
    public static object Create(IEnumerable<Follow.PlaceMarking> places, int session = 0) =>
        new { type = JsMessageType.SetMarking, session, places = places.Select(p => new { id = p.Place, count = p.Count }).ToArray() };
}

/// <summary>What the run made of a signal: fired how often, refused how often, and why (input places that lacked tokens).</summary>
public sealed record PlantFollowed(string Transition, string? Signal, int Fired, int Refused, string? Reason)
{
    /// <summary>The page had no run to fire it in (it was reloaded, say): no deviation of the plant.</summary>
    public bool NotRunning { get; init; }

    /// <summary>The following session the signal was sent in, so that a late answer is not counted in the next one.</summary>
    public int Session { get; init; }

    /// <summary>Transitions that follow no signal and fired by themselves before this one, since nothing else could take their tokens.</summary>
    public IReadOnlyList<SettledStep> SettledBefore { get; init; } = Array.Empty<SettledStep>();

    /// <summary>The same after it (and between its repetitions).</summary>
    public IReadOnlyList<SettledStep> Settled { get; init; } = Array.Empty<SettledStep>();

    /// <summary>With forced steps: the tokens the forced steps lacked, as far as the net had any to give.</summary>
    public int Missing { get; init; }

    /// <summary>The limit stopped the silent steps: a cycle of them.</summary>
    public bool SettledCapped { get; init; }
}

/// <summary>
/// One finding of the plugin's own check, as the page lists it. Kept apart from
/// the mapper's finding type so that this assembly's wire format does not
/// depend on it: the page reads the strings below and nothing else.
/// </summary>
/// <param name="Rule">The rule, for instance PT05.</param>
/// <param name="Severity">"error", "warning" or "information", in any case.</param>
/// <param name="Element">The PNML id of the element it is about, or null.</param>
/// <param name="Message">What is wrong, as a sentence.</param>
public sealed record HostFinding(string Rule, string Severity, string? Element, string Message);

/// <summary>
/// The message that hands the findings of the plugin's check to the page, which
/// lists them with the ones the modeler computes. Mirrors web/src/bridge.js.
/// </summary>
public static class HostFindingsMessage
{
    public static object Create(IEnumerable<HostFinding> findings) => new
    {
        type = JsMessageType.HostFindings,
        findings = findings
            .Select(f => new
            {
                rule = f.Rule,
                severity = f.Severity.ToLowerInvariant(),
                element = string.IsNullOrEmpty(f.Element) ? null : f.Element,
                message = f.Message,
            })
            .ToArray(),
    };
}

/// <summary>
/// Starts or ends a run on the canvas, as the Simulate button there does. The
/// page answers every request with one "simulation" message.
/// </summary>
public static class SimulateMessage
{
    public static object Create(bool active) => new { type = JsMessageType.Simulate, active };

    /// <summary>Starts a run at the initial marking, also when one is going: following the plant starts there.</summary>
    public static object Restart() => new { type = JsMessageType.Simulate, active = true, restart = true };
}

/// <summary>Opens a panel on the canvas, as its own button there does.</summary>
public static class ShowMessage
{
    public const string StateSpace = "stateSpace";
    public const string Properties = "properties";

    public static object Create(string what) => new { type = JsMessageType.Show, what };
}

/// <summary>
/// Asks the page to analyse the net and open the list; answered by "analysed".
/// </summary>
public static class AnalyseMessage
{
    public static object Create() => new { type = JsMessageType.Analyse };

    /// <summary>Also asks for the summary and the PNML the analysis was made from, to store the result in the document.</summary>
    public static object CreateWithSummary() => new { type = JsMessageType.Analyse, summary = true };
}

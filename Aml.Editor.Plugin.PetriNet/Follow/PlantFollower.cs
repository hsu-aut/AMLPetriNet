// Following the plant, without the window: from the values of the document (ValueWatch) to the
// signals the page fires (SignalBindings, SignalEdges), and the list of what the run made of
// them. The plugin shows the list under the canvas and saves it as a table.

using System.Globalization;
using System.Text;
using Aml.Editor.Plugin.PetriNet.Bridge;
using Aml.Engine.CAEX;

namespace Aml.Editor.Plugin.PetriNet.Follow;

/// <summary>A signal for the page: the transition (PNML id), how often it came, the value's name.</summary>
public sealed record PlantSignal(string Transition, int Count, string Signal);

/// <summary>One line of the list: when, which transition, which signal, what happened, whether the net disagreed.</summary>
public sealed record PlantEventRow(DateTime Time, string Transition, string Signal, string Result, bool Deviation);

public sealed class PlantFollower(Func<DateTime> now)
{
    private readonly SignalEdges _edges = new();
    private readonly List<PlantEventRow> _rows = new();
    private readonly HashSet<string> _said = new();
    private Dictionary<string, string> _names = new();
    private IReadOnlyList<string> _silent = [];

    /// <summary>The transitions that follow no signal; sent with every signal so the page can fire them where the net has no choice.</summary>
    public IReadOnlyList<string> Silent => _silent;

    /// <summary>How many rows the list keeps; older ones drop out, the counts go on.</summary>
    public const int MaxRows = 5000;

    /// <summary>How many steps without a signal the page fires at most around one signal (<c>SETTLE_LIMIT</c> of the page).</summary>
    public const int SettleLimit = 100;

    /// <summary>The number of this following session; answers of an earlier one are not counted.</summary>
    public int Session { get; private set; }

    /// <summary>Hears every row added, for a view of the list.</summary>
    public event Action<PlantEventRow>? Added;
    public SignalBindingList Bindings { get; private set; } = new([], []);
    public int Steps { get; private set; }
    public int Deviations { get; private set; }

    /// <summary>With forced steps: the tokens all forced steps lacked, as a measure of how far the plant went from the net.</summary>
    public int MissingTokens { get; private set; }
    public IReadOnlyList<PlantEventRow> Rows => _rows;

    public string Status =>
        $"Following the plant: {Steps} step{(Steps == 1 ? "" : "s")}, {Deviations} deviation{(Deviations == 1 ? "" : "s")}"
        + (MissingTokens > 0 ? $", {MissingTokens} token{(MissingTokens == 1 ? "" : "s")} missing." : ".");

    /// <summary>Starts anew on <paramref name="netIE"/>: its bindings, and the values held now as the start of every signal.</summary>
    public SignalBindingList Start(InternalElementType netIE)
    {
        _edges.Clear();
        _rows.Clear();
        _said.Clear();
        Steps = 0;
        Deviations = 0;
        MissingTokens = 0;
        Session++;
        Bindings = SignalBindings.Of(netIE);
        foreach (var problem in Bindings.Problems) Add(new PlantEventRow(now(), "", "", problem, false));
        _names = Bindings.Bindings.GroupBy(b => b.TransitionId).ToDictionary(g => g.Key, g => g.First().TransitionName);
        _silent = Bindings.Silent;
        foreach (var value in Bindings.Bindings.Select(b => b.Value).DistinctBy(v => v.ID))
            _edges.Take(value.ID ?? "", value.Attribute["Value"]?.Value);
        return Bindings;
    }

    /// <summary>The signals that came with these changes of the document.</summary>
    public IReadOnlyList<PlantSignal> Take(IEnumerable<ValueChange> changes)
    {
        var signals = new List<PlantSignal>();
        var byValue = Bindings.ByValue;
        foreach (var change in changes)
        {
            if (change.AttributePath != "Value" || !byValue.Contains(change.ElementId)) continue;
            var bound = byValue[change.ElementId].ToList();
            var step = _edges.Take(change.ElementId, change.Value);
            var signal = bound[0].Value.Name;
            if (step.Note != null && _said.Add(change.ElementId))
                Add(new PlantEventRow(now(), string.Join(", ", bound.Select(b => b.TransitionName)), signal, step.Note + "; it fires nothing", false));
            if (step.Capped)
                Add(new PlantEventRow(now(), string.Join(", ", bound.Select(b => b.TransitionName)), signal,
                    $"the counter jumped by more than {SignalEdges.MaxSteps}; {SignalEdges.MaxSteps} steps are fired", false));
            if (step.Steps > 0) signals.AddRange(bound.Select(b => new PlantSignal(b.TransitionId, step.Steps, signal)));
        }
        return signals;
    }

    /// <summary>What the run made of a signal.</summary>
    public void Took(PlantFollowed followed)
    {
        if (followed.Session != 0 && followed.Session != Session) return;
        var name = _names.TryGetValue(followed.Transition, out var n) ? n : followed.Transition;
        var signal = followed.Signal ?? "";
        AddSettled(followed.SettledBefore);
        if (followed.NotRunning)
        {
            Add(new PlantEventRow(now(), name, signal, "not taken: the net was not running", false));
            return;
        }
        if (followed.Fired > 0)
        {
            Steps += followed.Fired;
            Add(new PlantEventRow(now(), name, signal, followed.Fired == 1 ? "fired" : $"fired {followed.Fired} times", false));
        }
        if (followed.Refused > 0)
        {
            Deviations += followed.Refused;
            var times = followed.Refused == 1 ? "" : $" ({followed.Refused} times)";
            var forced = followed.Missing == 0 ? "" : $"; forced, {followed.Missing} token{(followed.Missing == 1 ? "" : "s")} missing";
            Add(new PlantEventRow(now(), name, signal, $"deviation{times}: the net does not allow it, {followed.Reason ?? "it cannot fire"}{forced}", true));
            MissingTokens += followed.Missing;
        }
        AddSettled(followed.Settled);
        if (followed.SettledCapped)
            Add(new PlantEventRow(now(), "", "", $"steps without a signal stopped at {SettleLimit} in a row: they may form a cycle", false));
    }

    private void AddSettled(IEnumerable<SettledStep> steps)
    {
        foreach (var step in steps)
            Add(new PlantEventRow(now(), step.Name, "", step.Count == 1 ? "fired without a signal" : $"fired without a signal {step.Count} times", false));
    }

    private void Add(PlantEventRow row)
    {
        _rows.Add(row);
        if (_rows.Count > MaxRows) _rows.RemoveRange(0, _rows.Count - MaxRows);
        Added?.Invoke(row);
    }

    /// <summary>The list as a table: semicolons, invariant time.</summary>
    public string Csv()
    {
        var text = new StringBuilder("Time;Transition;Signal;Result;Deviation\r\n");
        static string Cell(string s) => s.Contains(';') || s.Contains('"') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        foreach (var r in _rows)
            text.Append(r.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(';')
                .Append(Cell(r.Transition)).Append(';').Append(Cell(r.Signal)).Append(';').Append(Cell(r.Result)).Append(';')
                .Append(r.Deviation ? "yes" : "no").Append("\r\n");
        return text.ToString();
    }
}

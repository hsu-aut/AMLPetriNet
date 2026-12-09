// Following the marking, without the window: the values of the document (ValueWatch) that hold the
// tokens of places (MarkingBindings), as the places the page sets. The marking the plant publishes is the
// truth: nothing is replayed, so a step the document never saw (a value is sampled about once a second)
// cannot make the net drift.

using System.Globalization;
using System.Text;
using Aml.Engine.CAEX;

namespace Aml.Editor.Plugin.PetriNet.Follow;

/// <summary>A place (PNML id) and the number of tokens it holds now.</summary>
public sealed record PlaceMarking(string Place, int Count);

public sealed class MarkingFollower(Func<DateTime> now)
{
    private readonly List<PlantEventRow> _rows = new();
    private readonly Dictionary<string, int> _held = new();
    private readonly HashSet<string> _said = new();

    public const int MaxRows = PlantFollower.MaxRows;
    public const int MaxTokens = 1_000_000;

    /// <summary>The number of this following session; answers of an earlier one are not counted.</summary>
    public int Session { get; private set; }

    public event Action<PlantEventRow>? Added;
    public MarkingBindingList Bindings { get; private set; } = new([], []);
    public IReadOnlyList<PlantEventRow> Rows => _rows;

    /// <summary>How often a place was set to a marking different from the one it held.</summary>
    public int Changes { get; private set; }

    public string Status => $"Following the marking: {Bindings.Bindings.Count} place{(Bindings.Bindings.Count == 1 ? "" : "s")}, {Changes} change{(Changes == 1 ? "" : "s")}.";

    /// <summary>Starts anew on <paramref name="netIE"/>; returns the marking of every place that has a readable value now.</summary>
    public IReadOnlyList<PlaceMarking> Start(InternalElementType netIE)
    {
        _rows.Clear();
        _held.Clear();
        _said.Clear();
        Changes = 0;
        Session++;
        Bindings = MarkingBindings.Of(netIE);
        foreach (var problem in Bindings.Problems) Add(new PlantEventRow(now(), "", "", problem, false));
        var all = new List<PlaceMarking>();
        foreach (var b in Bindings.Bindings)
        {
            if (Read(b, b.Value.Attribute["Value"]?.Value) is { } count) { _held[b.PlaceId] = count; all.Add(new PlaceMarking(b.PlaceId, count)); }
        }
        return all;
    }

    /// <summary>The marking of every bound place as held now: sent again when the run on the page was changed by hand.</summary>
    public IReadOnlyList<PlaceMarking> Current() => _held.Select(h => new PlaceMarking(h.Key, h.Value)).ToList();

    /// <summary>The places whose marking changed with these changes of the document.</summary>
    public IReadOnlyList<PlaceMarking> Take(IEnumerable<ValueChange> changes)
    {
        var set = new Dictionary<string, PlaceMarking>();
        var byValue = Bindings.ByValue;
        foreach (var change in changes)
        {
            if (change.AttributePath != "Value" || !byValue.Contains(change.ElementId)) continue;
            foreach (var b in byValue[change.ElementId])
            {
                if (Read(b, change.Value) is not { } count) continue;
                if (_held.TryGetValue(b.PlaceId, out var before) && before == count) continue;
                _held[b.PlaceId] = count;
                Changes++;
                set[b.PlaceId] = new PlaceMarking(b.PlaceId, count);
                Add(new PlantEventRow(now(), b.PlaceName, b.Value.Name, $"marking {count}", false));
            }
        }
        return set.Values.ToList();
    }

    /// <summary>What the page made of it: places it did not know are a finding, said once.</summary>
    public void Took(int session, IEnumerable<string> unknown)
    {
        if (session != 0 && session != Session) return;
        foreach (var id in unknown)
            if (_said.Add("unknown:" + id)) Add(new PlantEventRow(now(), id, "", "not a place of the net shown; its marking is not set", true));
    }

    private int? Read(MarkingBinding b, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (uint.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n <= MaxTokens) return (int)n;
        if (_said.Add(b.Value.ID ?? b.PlaceId))
            Add(new PlantEventRow(now(), b.PlaceName, b.Value.Name,
                $"'{text.Trim()}' is no marking (a whole number from 0 to {MaxTokens}, written without a sign or a decimal point); the place keeps its last marking", true));
        return null;
    }

    /// <summary>The list as a table: semicolons, invariant time.</summary>
    public string Csv()
    {
        var text = new StringBuilder("Time;Place;Value;Result;Deviation\r\n");
        static string Cell(string s) => s.Contains(';') || s.Contains('"') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        foreach (var r in _rows)
            text.Append(r.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(';')
                .Append(Cell(r.Transition)).Append(';').Append(Cell(r.Signal)).Append(';').Append(Cell(r.Result)).Append(';')
                .Append(r.Deviation ? "yes" : "no").Append("\r\n");
        return text.ToString();
    }

    private void Add(PlantEventRow row)
    {
        _rows.Add(row);
        if (_rows.Count > MaxRows) _rows.RemoveRange(0, _rows.Count - MaxRows);
        Added?.Invoke(row);
    }
}

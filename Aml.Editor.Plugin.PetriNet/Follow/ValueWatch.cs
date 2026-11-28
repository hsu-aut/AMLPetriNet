// Taken as source from the AML 3D Viewer (AmlViewer3D, plugin/Aml.Editor.Plugin.Viewer3D/Bridge/ValueWatch.cs,
// branch feature/live-values, 2026-11-28), with its tests: plugins share no assembly in the editor's
// process. A change here belongs there too. Public here (the tests see no internals).
//
// The values of the open document as they change: the editor's attribute panel, or another
// plugin that writes into the same document (AMLOpcUa writes the plant's values while its
// live values run), changes an attribute's <Value>. The plugins share no code and no channel;
// they share the document the editor hands both of them. This listens to its XML and reports
// each attribute of an InternalElement whose value changed: set, emptied or removed (then none).
// Attributes of interfaces or roles are not the element's own and are left out, so are a
// changed unit or data type. New elements, links or alarms are no value changes: the page takes
// them in when it reads the document again.
//
// Names are compared without their namespace: CAEX 3.0 has one, CAEX 2.15 none.
//
// A server sends many values at once; they are gathered and reported together on the next
// turn of the caller's queue (`later`), the newest value per attribute.

using System.Xml.Linq;
using Aml.Engine.CAEX;

namespace Aml.Editor.Plugin.PetriNet.Follow;

/// <summary>An attribute's value now: the ID of its element, its path below the element ("Value", "Limits/High"), the value (null: none).</summary>
public sealed record ValueChange(string ElementId, string AttributePath, string? Value);

public sealed class ValueWatch : IDisposable
{
    private readonly XDocument? _xml;
    private readonly Action<IReadOnlyList<ValueChange>> _changed;
    private readonly Action<Action> _later;
    private readonly Dictionary<XElement, XElement> _pending = new();
    private readonly object _lock = new();
    private bool _queued;
    private bool _disposed;

    /// <param name="changed">Hears each batch, on the caller's queue.</param>
    /// <param name="later">Runs an action after the current changes, such as the dispatcher's BeginInvoke.</param>
    public ValueWatch(CAEXDocument document, Action<IReadOnlyList<ValueChange>> changed, Action<Action> later)
    {
        _changed = changed;
        _later = later;
        _xml = document.CAEXFile?.Node?.Document;
        if (_xml == null) return;
        _xml.Changing += OnChanging;
        _xml.Changed += OnChanged;
    }

    private static bool Is(XElement? e, string name) => e?.Name.LocalName == name;

    /// <summary>A <Value> about to be removed: its attribute is known only now.</summary>
    private void OnChanging(object? sender, XObjectChangeEventArgs e)
    {
        if (e.ObjectChange == XObjectChange.Remove && sender is XElement value && Is(value, "Value")) Note(value.Parent);
    }

    private void OnChanged(object? sender, XObjectChangeEventArgs e)
    {
        // A value is the text of an Attribute's <Value>: its text changed, or a text or the <Value> itself was added.
        // An XML attribute (Unit, AttributeDataType, Name) changing is no value.
        if (sender is XAttribute) return;
        var node = sender as XObject;
        var element = node as XElement ?? node?.Parent;
        if (element == null) return;
        if (Is(element, "Value")) Note(element.Parent);
        else if (node is not XElement) Note(element);
    }

    private void Note(XElement? attribute)
    {
        if (_disposed || !Is(attribute, "Attribute")) return;
        // The attribute must be the element's own: above its attribute chain lies the InternalElement itself.
        var top = attribute!.AncestorsAndSelf().TakeWhile(a => Is(a, "Attribute")).Last();
        if (top.Parent is not { } owner || !Is(owner, "InternalElement")) return;
        lock (_lock)
        {
            _pending[attribute] = owner;
            if (_queued) return;
            _queued = true;
        }
        _later(Flush);
    }

    private void Flush()
    {
        List<KeyValuePair<XElement, XElement>> pending;
        lock (_lock)
        {
            _queued = false;
            pending = _pending.ToList();
            _pending.Clear();
        }
        if (_disposed || pending.Count == 0) return;
        var batch = pending.Select(p => new ValueChange(
            (string?)p.Value.Attribute("ID") ?? "",
            string.Join("/", p.Key.AncestorsAndSelf().TakeWhile(a => Is(a, "Attribute")).Reverse().Select(a => (string?)a.Attribute("Name") ?? "")),
            p.Key.Elements().FirstOrDefault(v => Is(v, "Value")) is { } v ? v.Value : null)).ToList();
        _changed(batch);
    }

    public void Dispose()
    {
        _disposed = true;
        if (_xml == null) return;
        _xml.Changing -= OnChanging;
        _xml.Changed -= OnChanged;
    }
}

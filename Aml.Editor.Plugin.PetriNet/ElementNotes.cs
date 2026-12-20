// What the document says about a place or a transition in the two attributes a soft PLC reads: Condition
// on a transition, Actions on a place. The plugin neither interprets nor changes them (an Update keeps
// them, see PtWrite.IsLanguageOwned); it only shows them where the element is selected.

using Aml.Engine.CAEX;
using PtMapper.Conversion;

namespace Aml.Editor.Plugin.PetriNet;

/// <summary>One note of an element: the attribute's name and its value as the document holds it.</summary>
public sealed record ElementNote(string Name, string Value);

public static class ElementNotes
{
    /// <summary>Attributes shown, in this order.</summary>
    public static readonly string[] Names = { "Condition", "Actions" };

    /// <summary>The notes the element carries; those with an empty value are left out. Empty for an element without any.</summary>
    public static IReadOnlyList<ElementNote> Of(InternalElementType element)
    {
        var notes = new List<ElementNote>();
        foreach (var name in Names)
        {
            var value = element.Attribute[name]?.Value;
            if (!string.IsNullOrWhiteSpace(value)) notes.Add(new ElementNote(name, value!));
        }
        return notes;
    }

    /// <summary>The element of the net with that PNML id, or null.</summary>
    public static IReadOnlyList<ElementNote> Of(InternalElementType net, string pnmlId) =>
        CaexToPtNet.FindElement(net, pnmlId) is { } element ? Of(element) : Array.Empty<ElementNote>();

    /// <summary>
    /// The text of the strip for the element with that PNML id, or null where there is nothing to show (no such
    /// element, or neither attribute). The element is named as the canvas names it, which is not always the CAEX name.
    /// </summary>
    public static string? Describe(InternalElementType net, string pnmlId)
    {
        if (CaexToPtNet.FindElement(net, pnmlId) is not { } element) return null;
        var notes = Of(element);
        if (notes.Count == 0) return null;
        string? shown = null;
        if (net.CAEXParent is InstanceHierarchyType ih)
        {
            var index = CaexToPtNet.NetElements(ih).FindIndex(n => n.Node == net.Node);
            var nets = CaexToPtNet.Read(ih);
            if (index >= 0 && index < nets.Count) shown = nets[index].FindNode(pnmlId)?.Name;
        }
        return Line(shown ?? element.Name ?? pnmlId, notes);
    }

    /// <summary>The line the strip shows: "T1: Condition = ... | Actions = ...". Line breaks inside a value become spaces.</summary>
    public static string Line(string elementName, IReadOnlyList<ElementNote> notes) =>
        elementName + ":  " + string.Join("   |   ", notes.Select(n => $"{n.Name} = {n.Value.Replace("\r", " ").Replace("\n", " ")}"));
}

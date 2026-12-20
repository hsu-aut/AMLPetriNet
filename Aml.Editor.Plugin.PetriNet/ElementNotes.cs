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

    /// <summary>The line the strip shows: "T1: Condition = ... | Actions = ...". Line breaks inside a value become spaces.</summary>
    public static string Line(string elementName, IReadOnlyList<ElementNote> notes) =>
        elementName + ":  " + string.Join("   |   ", notes.Select(n => $"{n.Name} = {n.Value.Replace("\r", " ").Replace("\n", " ")}"));
}

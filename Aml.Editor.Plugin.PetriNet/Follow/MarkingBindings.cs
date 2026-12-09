// Which value of the document says how many tokens a place holds when the net follows the marking.
//
// The place carries a SignalInterface named "FollowMarking", linked (InternalLink, anywhere in the
// document) to a SignalInterface of an element with a Value attribute outside the nets: the value is the
// number of tokens (xs:unsignedInt). Places of several nets that are one place (a fusion) each carry their
// own link to the same element; this class does not merge by a Fusion attribute, the link is the binding.
// The links are written by whoever makes the model (the soft PLC of the MPS 500); the plugin only reads them.

using Aml.Engine.CAEX;
using Aml.Engine.CAEX.Extensions;
using PtMapper.Conversion;

namespace Aml.Editor.Plugin.PetriNet.Follow;

/// <summary>A place of the net (PNML id) and the value that holds its tokens.</summary>
public sealed record MarkingBinding(string PlaceId, string PlaceName, InternalElementType Place, InternalElementType Value);

public sealed record MarkingBindingList(IReadOnlyList<MarkingBinding> Bindings, IReadOnlyList<string> Problems)
{
    /// <summary>The bindings by the ID of the value's element.</summary>
    public ILookup<string, MarkingBinding> ByValue => Bindings.ToLookup(b => b.Value.ID ?? "");
}

public static class MarkingBindings
{
    /// <summary>The name of the interface a place carries to follow a value.</summary>
    public const string InterfaceName = "FollowMarking";

    /// <summary>The places of <paramref name="netIE"/> that follow a value, and what kept others from it.</summary>
    public static MarkingBindingList Of(InternalElementType netIE)
    {
        var bindings = new List<MarkingBinding>();
        var problems = new List<string>();
        if (netIE.CAEXParent is not InstanceHierarchyType ih || netIE.CAEXDocument is not { } doc) return new(bindings, problems);
        var index = CaexToPtNet.NetElements(ih).FindIndex(n => n.Node == netIE.Node);
        if (index < 0) return new(bindings, problems);
        var net = CaexToPtNet.Read(ih)[index];

        // The interfaces of the places, by their ID (a link names its side by it).
        var owners = new Dictionary<string, (string Id, string Name, InternalElementType Element)>(StringComparer.OrdinalIgnoreCase);
        foreach (var place in net.Places)
        {
            if (CaexToPtNet.FindElement(netIE, place.Id) is not { } element) continue;
            foreach (var i in element.ExternalInterface.Where(i => i.Name == InterfaceName && SignalBindings.IsSignal(i)))
                if (string.IsNullOrEmpty(i.ID)) problems.Add($"Place '{place.Name ?? element.Name}': its {InterfaceName} interface has no ID, so no link can name it.");
                else if (owners.TryGetValue(i.ID, out var first)) problems.Add($"Places '{first.Name}' and '{place.Name ?? element.Name}' share the interface ID {i.ID}; only the first follows a value.");
                else owners[i.ID] = (place.Id, place.Name ?? element.Name, element);
        }
        if (owners.Count == 0) return new(bindings, problems);

        var nets = doc.CAEXFile.InstanceHierarchy.SelectMany(CaexToPtNet.NetElements).Select(n => n.Node).ToHashSet();
        var linked = new Dictionary<string, InternalElementType>();
        foreach (var link in SignalBindings.AllLinks(doc))
        {
            var a = SignalBindings.Partner(doc, link.RefPartnerSideA);
            var b = SignalBindings.Partner(doc, link.RefPartnerSideB);
            if (a == null || b == null) continue;
            foreach (var (mine, other) in new[] { (a, b), (b, a) })
            {
                if (string.IsNullOrEmpty(mine.ID) || !owners.ContainsKey(mine.ID)) continue;
                if (!SignalBindings.IsSignal(other) || other.CAEXParent is not InternalElementType value) continue;
                if (value.Attribute["Value"] == null || nets.Contains(value.Node) || value.Node.Ancestors().Any(nets.Contains)) continue;
                if (linked.TryGetValue(mine.ID, out var already))
                {
                    if (already.Node != value.Node) problems.Add($"Place '{owners[mine.ID].Name}': its {InterfaceName} interface is linked to more than one value ('{already.Name}', '{value.Name}'); it follows the first.");
                    continue;
                }
                linked[mine.ID] = value;
            }
        }
        var bound = new HashSet<string>();
        foreach (var (interfaceId, owner) in owners)
        {
            if (linked.TryGetValue(interfaceId, out var value))
            {
                // One value per place: a second interface of the same place would make it jump between two numbers.
                if (bound.Add(owner.Id)) bindings.Add(new MarkingBinding(owner.Id, owner.Name, owner.Element, value));
                else problems.Add($"Place '{owner.Name}' has more than one {InterfaceName} interface linked to a value; it follows the first.");
            }
            else if (!owners.Any(o => o.Value.Id == owner.Id && o.Key != interfaceId && linked.ContainsKey(o.Key)))
                problems.Add($"Place '{owner.Name}': its {InterfaceName} interface is linked to no value; it keeps its initial marking.");
        }
        return new(bindings, problems);
    }
}

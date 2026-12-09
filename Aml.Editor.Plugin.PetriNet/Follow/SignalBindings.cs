// Which signal of the document fires which transition when the net follows the plant.
//
// A transition follows a value (an InternalElement with a Value attribute, such as one AMLOpcUa
// binds to an OPC UA node and keeps live)
//  - by a link: an InternalLink between a SignalInterface on the transition and a SignalInterface
//    on the value's element. Written by Bind into the net's element; the mapper reads only the
//    links of arc interfaces, so it passes this one by, and an Update keeps it. Bind and Unbind
//    touch only the interfaces they write themselves, named "FollowSignal"; links and interfaces
//    others made stay as they are (a link of others between SignalInterfaces is read as a binding
//    all the same);
//  - else by its name: the one element with a Value of the transition's name outside the nets.
//    Two or more of that name: none, and a problem says so.
// The same pattern the AML 3D Viewer uses for joints (its docs/live-values.md).

using Aml.Engine.CAEX;
using Aml.Engine.CAEX.Extensions;
using PtMapper.Conversion;

namespace Aml.Editor.Plugin.PetriNet.Follow;

/// <summary>A transition of the net and the value that fires it: by a link, or by the name.</summary>
public sealed record SignalBinding(string TransitionId, string TransitionName, InternalElementType Transition, InternalElementType Value, string How);

public sealed record SignalBindingList(IReadOnlyList<SignalBinding> Bindings, IReadOnlyList<string> Problems, IReadOnlyList<string>? SilentIds = null)
{
    /// <summary>The transitions (PNML ids) that follow no signal: the page fires them by itself where the net has no choice.</summary>
    public IReadOnlyList<string> Silent => SilentIds ?? Array.Empty<string>();

    /// <summary>The bindings by the ID of the value's element.</summary>
    public ILookup<string, SignalBinding> ByValue => Bindings.ToLookup(b => b.Value.ID ?? "");
}

public static class SignalBindings
{
    public const string SignalClass = "AutomationMLInterfaceClassLib/AutomationMLBaseInterface/Communication/SignalInterface";
    /// <summary>The name of the interfaces Bind writes, and the only ones Bind and Unbind remove.</summary>
    public const string InterfaceName = "FollowSignal";

    internal static bool IsSignal(ExternalInterfaceType i) =>
        (i.RefBaseClassPath ?? "").Split('/').LastOrDefault()?.Trim('[', ']') == "SignalInterface";

    /// <summary>The transitions of <paramref name="netIE"/> that follow a value, and what kept others from it.</summary>
    public static SignalBindingList Of(InternalElementType netIE)
    {
        var bindings = new List<SignalBinding>();
        var problems = new List<string>();
        var unclear = new HashSet<string>();
        if (netIE.CAEXParent is not InstanceHierarchyType ih || netIE.CAEXDocument is not { } doc) return new(bindings, problems);
        var index = CaexToPtNet.NetElements(ih).FindIndex(n => n.Node == netIE.Node);
        if (index < 0) return new(bindings, problems);
        var net = CaexToPtNet.Read(ih)[index];

        var linked = LinkedValues(netIE);
        var byName = Candidates(doc).ToLookup(e => e.Name);
        foreach (var t in net.Transitions)
        {
            if (CaexToPtNet.FindElement(netIE, t.Id) is not { } transition) continue;
            var name = t.Name ?? transition.Name;
            if (linked.TryGetValue(transition.Node, out var value))
            {
                bindings.Add(new SignalBinding(t.Id, name, transition, value, "link"));
                continue;
            }
            var named = byName[name].ToList();
            if (named.Count == 1) bindings.Add(new SignalBinding(t.Id, name, transition, named[0], "name"));
            else if (named.Count > 1) { unclear.Add(t.Id); problems.Add($"Transition '{name}': {named.Count} values have its name; it follows none. Bind it to one with Bind Signal."); }
        }
        var bound = bindings.Select(b => b.TransitionId).ToHashSet();
        return new(bindings, problems, net.Transitions.Select(t => t.Id).Where(id => !bound.Contains(id) && !unclear.Contains(id)).ToList());
    }

    /// <summary>The elements a transition may follow: those with a Value attribute in the instance hierarchies, outside the Petri nets.</summary>
    public static IReadOnlyList<InternalElementType> Candidates(CAEXDocument doc)
    {
        var nets = doc.CAEXFile.InstanceHierarchy.SelectMany(CaexToPtNet.NetElements).Select(n => n.Node).ToHashSet();
        return doc.CAEXFile.InstanceHierarchy
            .SelectMany(ih => ih.Descendants<InternalElementType>())
            .Where(e => e.Attribute["Value"] != null && !nets.Contains(e.Node) && !e.Node.Ancestors().Any(nets.Contains))
            .ToList();
    }

    /// <summary>Lets <paramref name="transition"/> follow <paramref name="value"/>: a SignalInterface on each, an InternalLink in the net between them.</summary>
    public static void Bind(InternalElementType transition, InternalElementType value)
    {
        // Only the binding written before goes; what others linked to the transition stays.
        Unbind(transition);
        var from = Signal(transition);
        var to = Signal(value);
        var net = transition.CAEXParent as InternalElementType
            ?? throw new InvalidOperationException($"'{transition.Name}' lies in no net.");
        var link = net.InternalLink.Append($"{transition.Name}FollowsSignal");
        link.RefPartnerSideA = from.ID;
        link.RefPartnerSideB = to.ID;
    }

    /// <summary>
    /// Takes away the binding Bind wrote: the links of the transition's "FollowSignal" interface, that
    /// interface, and the value's "FollowSignal" interface when nothing else is linked to it. False when
    /// the transition had none.
    /// </summary>
    public static bool Unbind(InternalElementType transition)
    {
        if (transition.CAEXDocument is not { } doc) return false;
        var mine = transition.ExternalInterface.Where(IsOwn).ToList();
        if (mine.Count == 0) return false;
        var ids = mine.Select(i => i.ID).Where(id => !string.IsNullOrEmpty(id)).ToHashSet();
        foreach (var link in AllLinks(doc).ToList())
        {
            var a = Partner(doc, link.RefPartnerSideA);
            var b = Partner(doc, link.RefPartnerSideB);
            var other = a != null && ids.Contains(a.ID) ? b : b != null && ids.Contains(b.ID) ? a : null;
            if (!(a != null && ids.Contains(a.ID)) && !(b != null && ids.Contains(b.ID))) continue;
            link.Remove();
            if (other != null && IsOwn(other) && !AllLinks(doc).Any(l => Names(doc, l, other.ID))) other.Remove();
        }
        foreach (var i in mine) i.Remove();
        return true;
    }

    /// <summary>Whether the transition carries a binding written by Bind.</summary>
    public static bool HasOwnBinding(InternalElementType transition) => transition.ExternalInterface.Any(IsOwn);

    private static bool IsOwn(ExternalInterfaceType i) => i.Name == InterfaceName && IsSignal(i);

    private static ExternalInterfaceType Signal(InternalElementType owner)
    {
        var existing = owner.ExternalInterface.FirstOrDefault(IsOwn);
        if (existing != null) return existing;
        var created = owner.ExternalInterface.Append(InterfaceName);
        created.RefBaseClassPath = ClassPath(owner.CAEXDocument);
        if (string.IsNullOrEmpty(created.ID)) created.ID = Guid.NewGuid().ToString();
        return created;
    }

    /// <summary>
    /// The SignalInterface class as the document can resolve it: by its path when the document holds
    /// the AutomationMLInterfaceClassLib itself, else through the alias of the base libraries it references.
    /// </summary>
    private static string ClassPath(CAEXDocument? doc)
    {
        if (doc == null || doc.CAEXFile.InterfaceClassLib.Any(l => l.Name == "AutomationMLInterfaceClassLib")) return SignalClass;
        var reference = doc.CAEXFile.ExternalReference.FirstOrDefault(r =>
            (r.Path ?? "").Contains("AutomationML_Base_Libraries", StringComparison.OrdinalIgnoreCase)
            || (r.Path ?? "").Contains("AutomationMLInterfaceClassLib", StringComparison.OrdinalIgnoreCase));
        return reference?.Alias is { Length: > 0 } alias ? $"{alias}@{SignalClass}" : SignalClass;
    }

    /// <summary>The value each transition of the net is linked to, by the transition's XML node.</summary>
    private static Dictionary<System.Xml.Linq.XElement, InternalElementType> LinkedValues(InternalElementType netIE)
    {
        var linked = new Dictionary<System.Xml.Linq.XElement, InternalElementType>();
        if (netIE.CAEXDocument is not { } doc) return linked;
        foreach (var link in AllLinks(doc))
        {
            var a = Partner(doc, link.RefPartnerSideA);
            var b = Partner(doc, link.RefPartnerSideB);
            if (a == null || b == null || !IsSignal(a) || !IsSignal(b)) continue;
            foreach (var (t, v) in new[] { (a, b), (b, a) })
            {
                if (t.CAEXParent is not InternalElementType transition || transition.CAEXParent is not InternalElementType parent
                    || parent.Node != netIE.Node || v.CAEXParent is not InternalElementType value) continue;
                if (value.Attribute["Value"] == null || linked.ContainsKey(transition.Node)) continue;
                linked[transition.Node] = value;
            }
        }
        return linked;
    }

    internal static IEnumerable<InternalLinkType> AllLinks(CAEXDocument doc) =>
        doc.CAEXFile.InstanceHierarchy.SelectMany(ih => ih.Descendants<InternalElementType>()).SelectMany(e => e.InternalLink);

    private static bool Names(CAEXDocument doc, InternalLinkType link, string? interfaceId) =>
        interfaceId != null && (Partner(doc, link.RefPartnerSideA)?.ID == interfaceId || Partner(doc, link.RefPartnerSideB)?.ID == interfaceId);

    /// <summary>The interface a link side names: by its ID (CAEX 3.0), or as "ElementID:InterfaceName" (CAEX 2.15).</summary>
    internal static ExternalInterfaceType? Partner(CAEXDocument doc, string? side)
    {
        if (string.IsNullOrEmpty(side)) return null;
        if (doc.FindByID(side, true, null) is ExternalInterfaceType byId) return byId;
        // The engine's index may not know an id renamed by editing the XML (Remove braces) until the file is loaded again.
        var scanned = ScanInterface(doc, side);
        if (scanned != null) return scanned;
        var colon = side.LastIndexOf(':');
        if (colon <= 0) return null;
        // An ID may carry braces of its own ({guid}); the bracketed form [ID]:[Name] wraps it once more.
        var raw = side[..colon];
        var owner = (doc.FindByID(raw, true, null) ?? doc.FindByID(raw.Trim('[', ']'), true, null)
            ?? doc.FindByID(raw.Trim('[', ']', '{', '}'), true, null)) as InternalElementType;
        return owner?.ExternalInterface.FirstOrDefault(i => i.Name == side[(colon + 1)..].Trim('[', ']'));
    }

    private static ExternalInterfaceType? ScanInterface(CAEXDocument doc, string id) =>
        doc.CAEXFile.InstanceHierarchy
            .SelectMany(ih => ih.Descendants<InternalElementType>())
            .SelectMany(e => e.ExternalInterface)
            .FirstOrDefault(i => string.Equals(i.ID, id, StringComparison.OrdinalIgnoreCase));
}

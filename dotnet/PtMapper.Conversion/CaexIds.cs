using System.Text.RegularExpressions;
using System.Xml.Linq;
using Aml.Engine.CAEX;

namespace PtMapper.Conversion;

/// <summary>What <see cref="CaexIds.RemoveBraces"/> did: how many ids it renamed, and the ones it left because the bare form was taken.</summary>
public sealed record BraceRemoval(int Renamed, IReadOnlyList<string> Kept);

/// <summary>
/// CAEX ids as the AML Editor and Aml.Engine write them: a GUID without braces. Documents written by earlier
/// versions of this mapper have them in braces; they keep them until the user asks for this rewrite.
/// </summary>
public static class CaexIds
{
    private static readonly Regex Braced = new(
        @"^\{([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\}$", RegexOptions.Compiled);

    private static readonly Regex Inline = new(
        @"\{([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\}", RegexOptions.Compiled);

    /// <summary>An id in the form it is compared in: a GUID without braces. Anything else stays as it is.</summary>
    public static string Normalize(string? id)
    {
        if (string.IsNullOrEmpty(id)) return id ?? "";
        var match = Braced.Match(id);
        return match.Success ? match.Groups[1].Value : id;
    }

    /// <summary>
    /// What the rewrite would do: the ID attributes in braces of the hierarchies written by this mapper (a net
    /// in them), and the ones that stay because the bare form is in use. Other hierarchies (FPD, foreign) and
    /// class libraries keep their ids; only the references to renamed ids are moved, in the whole file.
    /// </summary>
    private static (List<(XAttribute Attribute, string Bare)> Rename, List<string> Kept) Plan(CAEXDocument doc)
    {
        var root = doc.CAEXFile.Node;
        var taken = new HashSet<string>(root.DescendantsAndSelf().Attributes("ID").Select(a => a.Value), StringComparer.OrdinalIgnoreCase);
        var rename = new List<(XAttribute, string)>();
        var kept = new List<string>();

        foreach (var hierarchy in doc.CAEXFile.InstanceHierarchy.Where(CaexToPtNet.ContainsNet))
        foreach (var id in hierarchy.Node.DescendantsAndSelf().Attributes("ID"))
        {
            var match = Braced.Match(id.Value);
            if (!match.Success) continue;
            var bare = match.Groups[1].Value;
            if (!taken.Add(bare)) { kept.Add(id.Value); continue; }
            rename.Add((id, bare));
        }
        return (rename, kept);
    }

    /// <summary>The ids in braces the rewrite would rename (not the ones it would leave).</summary>
    public static int CountRemovable(CAEXDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        return Plan(doc).Rename.Count;
    }

    /// <summary>
    /// Renames the ids in braces of the Petri hierarchies to the bare GUID, and rewrites what points at them
    /// anywhere in the file: the sides of links (also the form "id:interface"), the values of attributes (refObj)
    /// and any other attribute or text that holds the id with its braces. Only GUIDs are touched. An id whose
    /// bare form is already in use stays and is listed.
    /// </summary>
    public static BraceRemoval RemoveBraces(CAEXDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var root = doc.CAEXFile.Node;
        var (plan, kept) = Plan(doc);
        if (plan.Count == 0) return new BraceRemoval(0, kept);

        var renamed = new HashSet<string>(plan.Select(p => p.Attribute.Value), StringComparer.OrdinalIgnoreCase);   // braced forms that became bare
        foreach (var (attribute, bare) in plan) attribute.Value = bare;

        string Rewrite(string text) => Inline.Replace(text, m => renamed.Contains(m.Value) ? m.Groups[1].Value : m.Value);

        foreach (var element in root.DescendantsAndSelf())
        {
            foreach (var attribute in element.Attributes().Where(a => a.Name.LocalName != "ID").ToList())
                if (attribute.Value.Contains('{')) attribute.Value = Rewrite(attribute.Value);
            if (!element.HasElements && element.Value.Contains('{') && element.FirstNode is XText text)
                text.Value = Rewrite(text.Value);
        }
        return new BraceRemoval(plan.Count, kept);
    }
}

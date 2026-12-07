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

    /// <summary>The ids in braces the rewrite would rename.</summary>
    public static int CountRemovable(CAEXDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        return doc.CAEXFile.Node.DescendantsAndSelf().Attributes("ID").Count(a => Braced.IsMatch(a.Value));
    }

    /// <summary>
    /// Renames every id in braces to the bare GUID, and rewrites what points at it: the sides of links
    /// (also the form "id:interface"), the values of attributes (refObj) and any other attribute or text that
    /// holds the id with its braces. Only GUIDs are touched. An id whose bare form is already in use stays and is listed.
    /// </summary>
    public static BraceRemoval RemoveBraces(CAEXDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var root = doc.CAEXFile.Node;

        var taken = new HashSet<string>(root.DescendantsAndSelf().Attributes("ID").Select(a => a.Value), StringComparer.OrdinalIgnoreCase);
        var renamed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // braced forms that became bare
        var kept = new List<string>();

        foreach (var id in root.DescendantsAndSelf().Attributes("ID").ToList())
        {
            var match = Braced.Match(id.Value);
            if (!match.Success) continue;
            var bare = match.Groups[1].Value;
            if (taken.Contains(bare)) { kept.Add(id.Value); continue; }
            taken.Add(bare);
            renamed.Add(id.Value);
            id.Value = bare;
        }
        if (renamed.Count == 0) return new BraceRemoval(0, kept);

        string Rewrite(string text) => Inline.Replace(text, m => renamed.Contains(m.Value) ? m.Groups[1].Value : m.Value);

        foreach (var element in root.DescendantsAndSelf())
        {
            foreach (var attribute in element.Attributes().Where(a => a.Name.LocalName != "ID").ToList())
                if (attribute.Value.Contains('{')) attribute.Value = Rewrite(attribute.Value);
            if (!element.HasElements && element.Value.Contains('{') && element.FirstNode is XText text)
                text.Value = Rewrite(text.Value);
        }
        return new BraceRemoval(renamed.Count, kept);
    }
}

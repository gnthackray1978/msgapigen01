#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Api.AncestryLinks;

public record AncestryPersonLink(string SourceName, string Url);
public record AncestryTree(int Id, string Name, string? AncestryLink);
public record AncestryLinkProposal(int? TreeId, string SourceName, string? TreeName, string Url,
    string? ExistingUrl, string Status, string MatchKind);

/// <summary>Reads a narrow Ancestry search-result fragment as text; never renders HTML or fetches URLs.</summary>
public static class AncestryLinkParser
{
    public const int MaxBytes = 1024 * 1024;
    public const int MaxLinks = 5000;
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(1);
    private static readonly Regex PersonPath = new(@"^/family-tree/person/tree/([0-9]{1,20})/person/([0-9]{1,20})$", RegexOptions.CultureInvariant, RegexTimeout);
    private static readonly Regex CmPrefix = new(@"^_[0-9]+(?:\.[0-9]+)?_", RegexOptions.CultureInvariant, RegexTimeout);
    private static readonly Regex Lineage = new(@"_(?:mat[pm]?|pat[pm]?|unk)(?:_|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout);

    public static IReadOnlyList<AncestryLinkProposal> Preview(string html, IReadOnlyList<AncestryTree> trees)
    {
        ArgumentNullException.ThrowIfNull(trees);
        var links = Parse(html);
        var names = trees.Where(tree => !string.IsNullOrWhiteSpace(tree.Name))
            .GroupBy(tree => tree.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.OrdinalIgnoreCase);
        var proposals = links.Select(link =>
        {
            var exact = names.GetValueOrDefault(link.SourceName) ?? Array.Empty<AncestryTree>();
            var candidates = exact.Length > 0 ? exact : Variants(link.SourceName)
                .Where(names.ContainsKey).SelectMany(name => names[name]).DistinctBy(tree => tree.Id).ToArray();
            var kind = exact.Length > 0 ? "exact" : "annotated";
            if (candidates.Length == 0) return new AncestryLinkProposal(null, link.SourceName, null, link.Url, null, "unmatched", kind);
            if (candidates.Length != 1) return new AncestryLinkProposal(null, link.SourceName, null, link.Url, null, "ambiguous", kind);
            var tree = candidates[0];
            var status = string.IsNullOrEmpty(tree.AncestryLink) ? "ready"
                : tree.AncestryLink == link.Url ? "unchanged" : "conflict";
            return new AncestryLinkProposal(tree.Id, link.SourceName, tree.Name, link.Url, tree.AncestryLink, status, kind);
        }).ToArray();

        var repeatedNames = links.GroupBy(link => link.SourceName, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var repeatedIds = proposals.Where(row => row.TreeId.HasValue).GroupBy(row => row.TreeId!.Value)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
        var repeatedUrls = links.GroupBy(link => link.Url, StringComparer.Ordinal)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        return proposals.Select(row => repeatedNames.Contains(row.SourceName) || repeatedUrls.Contains(row.Url)
                || (row.TreeId.HasValue && repeatedIds.Contains(row.TreeId.Value))
            ? row with { Status = "duplicate" } : row).ToArray();
    }

    private static IEnumerable<string> Variants(string name)
    {
        var variants = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { name, CmPrefix.Replace(name, "", 1) };
        foreach (var variant in variants.ToArray())
        {
            var suffix = Lineage.Match(variant);
            if (suffix.Success && suffix.Index > 0) variants.Add(variant[..suffix.Index]);
        }
        return variants;
    }

    public static IReadOnlyList<AncestryPersonLink> Parse(string html)
    {
        if (string.IsNullOrWhiteSpace(html) || html.Length > MaxBytes || Encoding.UTF8.GetByteCount(html) > MaxBytes)
            throw new InvalidDataException("Paste search-result HTML no larger than 1 MiB.");
        var result = new List<AncestryPersonLink>();
        var inRow = false;
        AncestryPersonLink? row = null;
        string? href = null;
        StringBuilder? label = null;
        for (var index = 0; index < html.Length;)
        {
            var opening = html.IndexOf('<', index);
            if (opening < 0)
            {
                label?.Append(html.AsSpan(index));
                break;
            }
            label?.Append(html.AsSpan(index, opening - index));
            if (html.AsSpan(opening).StartsWith("<!--", StringComparison.Ordinal))
            {
                var endComment = html.IndexOf("-->", opening + 4, StringComparison.Ordinal);
                if (endComment < 0) throw BadHtml();
                index = endComment + 3;
                continue;
            }
            var end = TagEnd(html, opening + 1);
            var tag = ReadTag(html.AsSpan(opening + 1, end - opening - 1));
            index = end + 1;
            if (!tag.Closing && tag.Name is "template" or "noscript")
                throw new InvalidDataException("Paste the visible result table without template or noscript content.");
            if (!tag.Closing && tag.Name is "script" or "style")
            {
                var close = FindRawClose(html, index, tag.Name);
                if (close < 0) throw BadHtml();
                index = TagEnd(html, close + 2) + 1;
                continue;
            }
            if (tag.Name == "tr")
            {
                if (!tag.Closing)
                {
                    if (inRow) throw BadHtml();
                    if (HasClass(tag.Attributes, "resultItem")) { inRow = true; row = null; }
                }
                else if (inRow)
                {
                    if (label != null) throw BadHtml();
                    if (row != null)
                    {
                        result.Add(row);
                        if (result.Count > MaxLinks) throw new InvalidDataException("The HTML contains more than 5,000 person links.");
                    }
                    inRow = false;
                }
            }
            if (tag.Name != "a" || !inRow) continue;
            if (!tag.Closing)
            {
                if (label != null) throw BadHtml();
                if (!HasClass(tag.Attributes, "underline")) continue;
                if (row != null) throw new InvalidDataException("A search row contains more than one main person link.");
                if (!tag.Attributes.TryGetValue("href", out href)) throw BadHtml();
                var path = PersonPath.Match(href);
                if (!path.Success || path.Groups[1].Value.All(c => c == '0') || path.Groups[2].Value.All(c => c == '0'))
                    throw new InvalidDataException("A main result link is not a supported Ancestry person path.");
                href = $"https://www.ancestry.co.uk/family-tree/tree/{path.Groups[1].Value}/family?cfpid={path.Groups[2].Value}";
                label = new StringBuilder();
            }
            else if (label != null)
            {
                var name = WebUtility.HtmlDecode(label.ToString()).Trim();
                if (name.EndsWith(',')) name = name[..^1].TrimEnd();
                if (name.Length == 0 || name.Length > 1000 || name.Any(char.IsControl))
                    throw new InvalidDataException("A main result link has an invalid or missing name.");
                row = new AncestryPersonLink(name, href!);
                label = null;
            }
        }
        if (inRow || label != null) throw BadHtml();
        if (result.Count == 0) throw new InvalidDataException("No main Ancestry person links were found in the pasted search results.");
        return result;
    }

    private static bool HasClass(IReadOnlyDictionary<string, string> attributes, string name) =>
        attributes.TryGetValue("class", out var classes) && classes.Split(new[] { ' ', '\t', '\n', '\r', '\f' }, StringSplitOptions.RemoveEmptyEntries).Contains(name, StringComparer.Ordinal);

    private static int FindRawClose(string html, int start, string name)
    {
        var marker = "</" + name;
        while (start < html.Length)
        {
            var found = html.IndexOf(marker, start, StringComparison.OrdinalIgnoreCase);
            if (found < 0) return -1;
            var after = found + marker.Length;
            if (after < html.Length && (html[after] == '>' || char.IsWhiteSpace(html[after]))) return found;
            start = after;
        }
        return -1;
    }

    private static int TagEnd(string html, int start)
    {
        char quote = '\0';
        for (var index = start; index < html.Length; index++)
        {
            var c = html[index];
            if (quote != '\0') { if (c == quote) quote = '\0'; }
            else if (c is '\'' or '"') quote = c;
            else if (c == '>') return index;
            else if (c == '<') throw BadHtml();
        }
        throw BadHtml();
    }

    private sealed record Tag(string Name, bool Closing, IReadOnlyDictionary<string, string> Attributes);
    private static Tag ReadTag(ReadOnlySpan<char> text)
    {
        text = text.Trim();
        if (text.IsEmpty || text[0] is '!' or '?') return new Tag("", false, new Dictionary<string, string>());
        var closing = text[0] == '/';
        if (closing) text = text[1..].TrimStart();
        var length = 0;
        while (length < text.Length && (char.IsLetterOrDigit(text[length]) || text[length] is '-' or ':')) length++;
        if (length == 0) throw BadHtml();
        var name = text[..length].ToString().ToLowerInvariant();
        text = text[length..];
        var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (closing) return new Tag(name, true, attributes);
        while (!(text = text.TrimStart()).IsEmpty && text[0] != '/')
        {
            length = 0;
            while (length < text.Length && !char.IsWhiteSpace(text[length]) && text[length] is not '=' and not '/') length++;
            if (length == 0) throw BadHtml();
            var key = text[..length].ToString();
            text = text[length..].TrimStart();
            var value = "";
            if (!text.IsEmpty && text[0] == '=')
            {
                text = text[1..].TrimStart();
                if (text.IsEmpty) throw BadHtml();
                if (text[0] is '\'' or '"')
                {
                    var end = text[1..].IndexOf(text[0]);
                    if (end < 0) throw BadHtml();
                    value = text.Slice(1, end).ToString();
                    text = text[(end + 2)..];
                }
                else
                {
                    length = 0;
                    while (length < text.Length && !char.IsWhiteSpace(text[length])) length++;
                    value = text[..length].ToString(); text = text[length..];
                }
            }
            if (!attributes.TryAdd(key, WebUtility.HtmlDecode(value))) throw BadHtml();
        }
        return new Tag(name, false, attributes);
    }

    private static InvalidDataException BadHtml() => new("The pasted search-result HTML is incomplete or malformed.");
}

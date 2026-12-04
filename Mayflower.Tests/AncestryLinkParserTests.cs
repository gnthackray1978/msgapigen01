using System.IO;
using Api.AncestryLinks;

namespace Mayflower.Tests;

public class AncestryLinkParserTests
{
    private const string Url = "https://www.ancestry.co.uk/family-tree/tree/212796605/family?cfpid=332814650819";
    private static string Row(string name, string path = "/family-tree/person/tree/212796605/person/332814650819") =>
        $"<tr class=\"resultItem\"><td class=\"resultItemName\"><a class=\"underline\" href=\"{path}\">{name}, </a></td>"
        + "<td><a class=\"errors\" href=\"/family-tree/person/tree/212796605/person/332814650819/facts?showpossibleerrors=true\">Errors</a>"
        + "<a href=\"/family-tree/person/tree/212796605/person/332814650819/hints\">Hints</a></td></tr>";

    [Fact]
    public void Parser_UsesOnlyMainAnchorsAndProducesTheRequestedUkFamilyView()
    {
        var result = Assert.Single(AncestryLinkParser.Parse("<tbody>" + Row("_23_Anna!Fowler_mat") + "</tbody>"));
        Assert.Equal("_23_Anna!Fowler_mat", result.SourceName);
        Assert.Equal(Url, result.Url);
    }

    [Fact]
    public void Parser_DecodesEntitiesAndAllowsNestedLabelMarkupAndQuotedDelimiters()
    {
        var html = "<TR class='resultItem' title='A > B'><td><A CLASS='other underline' HREF='/family-tree/person/tree/12/person/34'>"
            + " <span>Anne &amp; John O&#39;Neill</span>, </A></td></TR>";
        var link = Assert.Single(AncestryLinkParser.Parse(html));
        Assert.Equal("Anne & John O'Neill", link.SourceName);
        Assert.Equal("https://www.ancestry.co.uk/family-tree/tree/12/family?cfpid=34", link.Url);
    }

    [Fact]
    public void Preview_UsesExactNameBeforeAnnotationHeuristics()
    {
        var rows = AncestryLinkParser.Preview(Row(" _23_Anna!Fowler_mat "), new[] {
            new AncestryTree(1, "_23_Anna!Fowler_mat", null), new AncestryTree(2, "Anna!Fowler", null) });
        var result = Assert.Single(rows);
        Assert.Equal(1, result.TreeId);
        Assert.Equal("ready", result.Status);
        Assert.Equal("exact", result.MatchKind);
    }

    [Theory]
    [InlineData("_23_Anna!Fowler_mat", "Anna!Fowler")]
    [InlineData("_23.5_Anna!Fowler_matp_c3!1", "Anna!Fowler")]
    [InlineData("_23_cathy!straight_AH_unk", "cathy!straight_AH")]
    [InlineData("Anna!Fowler_patm", "Anna!Fowler")]
    [InlineData("_23_Anna!Fowler", "Anna!Fowler")]
    public void Preview_ProposesOnlyKnownAnnotationVariants(string displayed, string stored)
    {
        var result = Assert.Single(AncestryLinkParser.Preview(Row(displayed), new[] { new AncestryTree(7, stored, null) }));
        Assert.Equal(7, result.TreeId);
        Assert.Equal("annotated", result.MatchKind);
        Assert.Equal("ready", result.Status);
    }

    [Theory]
    [InlineData("Anna2", "Anna")]
    [InlineData("Anna_fnd", "Anna")]
    [InlineData("Anna_matilda", "Anna")]
    [InlineData("Anna_patrick", "Anna")]
    [InlineData("Anna!Fowler", "Anna Fowler")]
    public void Preview_DoesNotStripArbitraryNameCharacters(string displayed, string stored) =>
        Assert.Equal("unmatched", Assert.Single(AncestryLinkParser.Preview(Row(displayed), new[] { new AncestryTree(7, stored, null) })).Status);

    [Fact]
    public void Preview_MatchesCaseInsensitivelyAndTrimsStoredNames()
    {
        var result = Assert.Single(AncestryLinkParser.Preview(Row("anna!FOWLER"), new[] { new AncestryTree(7, " Anna!Fowler ", null) }));
        Assert.Equal("exact", result.MatchKind);
        Assert.Equal(7, result.TreeId);
    }

    [Fact]
    public void Preview_LeavesExistingDifferentLinksAsConflictsAndSameLinksUnchanged()
    {
        var result = Assert.Single(AncestryLinkParser.Preview(Row("Anna"), new[] { new AncestryTree(7, "Anna", "https://www.ancestry.co.uk/existing") }));
        Assert.Equal("conflict", result.Status);
        Assert.Equal("https://www.ancestry.co.uk/existing", result.ExistingUrl);
        result = Assert.Single(AncestryLinkParser.Preview(Row("Anna"), new[] { new AncestryTree(7, "Anna", Url) }));
        Assert.Equal("unchanged", result.Status);
        result = Assert.Single(AncestryLinkParser.Preview(Row("Anna"), new[] { new AncestryTree(7, "Anna", "   ") }));
        Assert.Equal("conflict", result.Status);
    }

    [Fact]
    public void Preview_BlocksExactAndAnnotationCollisions()
    {
        var exact = Assert.Single(AncestryLinkParser.Preview(Row("Anna"), new[] { new AncestryTree(1, "Anna", null), new AncestryTree(2, "ANNA", null) }));
        Assert.Equal("ambiguous", exact.Status);
        Assert.Null(exact.TreeId);
        var annotated = Assert.Single(AncestryLinkParser.Preview(Row("_23_Anna_mat"), new[] { new AncestryTree(1, "Anna", null), new AncestryTree(2, "_23_Anna", null) }));
        Assert.Equal("ambiguous", annotated.Status);
    }

    [Fact]
    public void Preview_BlocksRepeatedNamesRepeatedUrlsAndDifferentAliasesForOneTarget()
    {
        var trees = new[] { new AncestryTree(1, "Anna", null), new AncestryTree(2, "Other", null) };
        var repeatedNames = AncestryLinkParser.Preview(Row("Anna") + Row("ANNA", "/family-tree/person/tree/12/person/35"), trees);
        Assert.All(repeatedNames, row => Assert.Equal("duplicate", row.Status));
        var repeatedUrls = AncestryLinkParser.Preview(Row("Anna") + Row("Other"), trees);
        Assert.All(repeatedUrls, row => Assert.Equal("duplicate", row.Status));
        var aliases = AncestryLinkParser.Preview(Row("Anna") + Row("_23_Anna_mat", "/family-tree/person/tree/12/person/35"), trees);
        Assert.All(aliases, row => Assert.Equal("duplicate", row.Status));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://evil.example/family-tree/person/tree/12/person/34")]
    [InlineData("//evil.example/family-tree/person/tree/12/person/34")]
    [InlineData("https://www.ancestry.co.uk/family-tree/person/tree/12/person/34")]
    [InlineData("/family-tree/person/tree/12/person/34?next=https://evil.example")]
    [InlineData("/family-tree/person/tree/12/person/34/facts")]
    [InlineData("/family-tree/person/tree/0/person/34")]
    [InlineData("/family-tree/person/tree/12/person/0")]
    [InlineData("/family-tree/person/tree/12/person/-34")]
    public void Parser_RejectsUnsupportedOrUntrustedMainLinks(string path) =>
        Assert.Throws<InvalidDataException>(() => AncestryLinkParser.Parse(Row("Anna", path)));

    [Theory]
    [InlineData("")]
    [InlineData("not html")]
    [InlineData("<tr class=\"resultItem\"><a class=\"underline\" href=\"unfinished>")]
    [InlineData("<tr class=\"resultItem\"><a class=\"underline\" href=\"/family-tree/person/tree/12/person/34\">Anna</tr>")]
    [InlineData("<tr class=\"resultItem\"><a class=\"underline\" href=\"/family-tree/person/tree/12/person/34\">Anna</a>")]
    public void Parser_RejectsMissingOrMalformedResultHtml(string html) =>
        Assert.Throws<InvalidDataException>(() => AncestryLinkParser.Parse(html));

    [Fact]
    public void Parser_IgnoresCommentsScriptsAndNonResultRows()
    {
        var html = "<!--" + Row("Comment") + "--><script>const ignored = '" + Row("Script") + "';</script>"
            + "<tr><td><a class=\"underline\" href=\"/family-tree/person/tree/12/person/35\">Other row</a></td></tr>" + Row("Anna");
        Assert.Equal("Anna", Assert.Single(AncestryLinkParser.Parse(html)).SourceName);
    }

    [Fact]
    public void Parser_DoesNotTreatScriptClosingPrefixesAsTheClosingTag()
    {
        var html = "<script></scripted>" + Row("Hidden") + "</script>" + Row("Anna");
        Assert.Equal("Anna", Assert.Single(AncestryLinkParser.Parse(html)).SourceName);
    }

    [Fact]
    public void Parser_RejectsMultipleMainLinksInARowAndDuplicateAttributes()
    {
        Assert.Throws<InvalidDataException>(() => AncestryLinkParser.Parse(Row("Anna").Replace("</td></tr>", "<a class=\"underline\" href=\"/family-tree/person/tree/12/person/35\">Other</a></td></tr>")));
        Assert.Throws<InvalidDataException>(() => AncestryLinkParser.Parse(Row("Anna").Replace("class=\"underline\"", "class=\"underline\" href=\"evil\"")));
    }

    [Fact]
    public void Parser_EnforcesUtf8ByteAndLinkLimits()
    {
        Assert.Throws<InvalidDataException>(() => AncestryLinkParser.Parse(new string('x', AncestryLinkParser.MaxBytes + 1)));
        Assert.Throws<InvalidDataException>(() => AncestryLinkParser.Parse(new string('\u4e2d', AncestryLinkParser.MaxBytes / 2)));
        var smallRow = "<tr class=resultItem><a class=underline href=/family-tree/person/tree/1/person/2>A</a></tr>";
        Assert.Throws<InvalidDataException>(() => AncestryLinkParser.Parse(string.Concat(Enumerable.Repeat(smallRow, AncestryLinkParser.MaxLinks + 1))));
    }
}

using System.Globalization;
using Drawio;

namespace AurorisNet.Umbraco.Drawio.Tests;

/// <summary>
/// Which addresses reach a page as links: the block's own link and every region of the stored map. An editor's browser
/// writes both, so anything it stored must be read as untrusted.
/// </summary>
public sealed class DiagramLinkTests
{
    [Theory]
    [InlineData("/room")]
    [InlineData("/room?floor=2#desk")]
    [InlineData("#top")]
    [InlineData("?page=2")]
    [InlineData("page/sub")]
    [InlineData("plan.html")]
    [InlineData("https://example.org/a?b=c#d")]
    [InlineData("http://example.org")]
    [InlineData("HTTPS://EXAMPLE.ORG/A")]
    [InlineData("mailto:a@example.org")]
    [InlineData("tel:+15551234")]
    public void Site_paths_anchors_and_web_mail_and_phone_addresses_are_links(string href) => Assert.True(DiagramFigure.IsSafeLink(href));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    // A script or a document in the address itself.
    [InlineData("javascript:alert(1)")]
    [InlineData("javascript:")]
    [InlineData("JAVASCRIPT:alert(1)")]
    [InlineData("JaVaScRiPt:alert(1)")]
    [InlineData("javascript://example.org/%0Aalert(1)")]
    [InlineData("javascript:alert(1)//https://example.org/")]
    [InlineData("vbscript:msgbox(1)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("DATA:text/html;base64,PHNjcmlwdD5hbGVydCgxKTwvc2NyaXB0Pg==")]
    [InlineData("data:image/svg+xml;base64,PHN2Zy8+")]
    [InlineData("view-source:javascript:alert(1)")]
    // A browser drops white space and control characters from an address before it reads the scheme.
    [InlineData(" javascript:alert(1)")]
    [InlineData("\tjavascript:alert(1)")]
    [InlineData("\njavascript:alert(1)")]
    [InlineData("\u0001javascript:alert(1)")]
    [InlineData("\u00a0javascript:alert(1)")]
    [InlineData("java\tscript:alert(1)")]
    [InlineData("java\nscript:alert(1)")]
    [InlineData("java\rscript:alert(1)")]
    [InlineData("javascript\u0000:alert(1)")]
    [InlineData("javascript:alert(1) ")]
    [InlineData(" https://example.org")]
    [InlineData("https://example.org ")]
    [InlineData("/room\u0000")]
    // An encoded letter names no scheme, and a colon before the first slash is not a path either.
    [InlineData("%6Aavascript:alert(1)")]
    [InlineData("1javascript:alert(1)")]
    // Other schemes.
    [InlineData("ftp://example.org/a")]
    [InlineData("file:///etc/passwd")]
    [InlineData("blob:https://example.org/1")]
    [InlineData("ws://example.org/")]
    // Another host without a scheme. A browser reads a backslash as a slash, and drops the tab.
    [InlineData("//evil.example/x")]
    [InlineData("///evil.example/x")]
    [InlineData("/\\evil.example/x")]
    [InlineData("\\\\evil.example\\x")]
    [InlineData("\\/evil.example/x")]
    [InlineData("/\t/evil.example/x")]
    [InlineData("https:\\\\evil.example")]
    public void Scripts_other_schemes_and_disguised_addresses_are_not_links(string? href) => Assert.False(DiagramFigure.IsSafeLink(href));

    [Fact]
    public void A_stored_map_keeps_its_safe_regions_and_their_drawn_shapes()
    {
        var map = DiagramMap.Read("""
            {"viewBox":"-0.5 -0.5 121 61.25","links":[
              {"href":"/room","label":"Room A","newTab":true,
               "shapes":[{"d":"M 0 0 H 12 V 8 Z","transform":"rotate(12)"},{"d":"  "},{"transform":"scale(2)"},null]},
              {"href":"javascript:alert(1)","label":"Script","shapes":[{"d":"M 1 1 L 10 10"}]},
              {"href":"https://example.org/","shapes":[{"d":"M 2 2 L 9 9","strokeWidth":6.5}]},
              {"href":"/blank","shapes":[{"d":""}]},
              {"href":"/empty","shapes":[]},
              {"href":"/missing"},
              {"label":"No address","shapes":[{"d":"M 3 3 H 4"}]},
              null]}
            """);
        Assert.NotNull(map);
        Assert.Equal("-0.5 -0.5 121 61.25", map.ViewBox);
        Assert.Equal(["/room", "https://example.org/"], map.Links.Select(link => link.Href));

        var room = map.Links[0];
        Assert.Equal("Room A", room.Label);
        Assert.True(room.NewTab);
        var outline = Assert.Single(room.Shapes);
        Assert.Equal("M 0 0 H 12 V 8 Z", outline.D);
        Assert.Equal("rotate(12)", outline.Transform);
        Assert.Null(outline.StrokeWidth);

        var line = map.Links[1];
        Assert.Null(line.Label);
        Assert.False(line.NewTab);
        Assert.Equal(6.5, Assert.Single(line.Shapes).StrokeWidth);
    }

    /// <summary>The map is a text property of the media item, so a page must still render when it holds anything else.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("\"map\"")]
    [InlineData("{}")]
    [InlineData("""{"viewBox":"0 0 40 20"}""")]
    [InlineData("""{"viewBox":"0 0 40 20","links":null}""")]
    [InlineData("""{"viewBox":"0 0 40 20","links":[]}""")]
    [InlineData("""{"viewBox":"0 0 40 20","links":[null]}""")]
    [InlineData("""{"viewBox":"0 0 40 20","links":{}}""")]
    [InlineData("""{"viewBox":"0 0 40 20","links":"/room"}""")]
    [InlineData("""{"viewBox":40,"links":[{"href":"/room","shapes":[{"d":"M 0 0 H 4"}]}]}""")]
    [InlineData("""{"viewBox":"0 0 40 20","links":[{"href":5,"shapes":[{"d":"M 0 0 H 4"}]}]}""")]
    [InlineData("""{"viewBox":"0 0 40 20","links":[{"href":"/room","shapes":"M 0 0 H 4"}]}""")]
    [InlineData("""{"viewBox":"0 0 40 20","links":[{"href":"/room","shapes":[{"d":"M 0 0 H 4","strokeWidth":"wide"}]}]}""")]
    [InlineData("""{"viewBox":"0 0 40 20","links":[{"href":"/room","newTab":"yes","shapes":[{"d":"M 0 0 H 4"}]}]}""")]
    // Regions that are all unsafe or have nothing drawn leave no map.
    [InlineData("""{"viewBox":"0 0 40 20","links":[{"href":"javascript:alert(1)","shapes":[{"d":"M 0 0 H 4"}]}]}""")]
    [InlineData("""{"viewBox":"0 0 40 20","links":[{"href":"/room","shapes":[{"d":" "}]},{"href":"/hall"}]}""")]
    public void Anything_else_stored_as_a_map_is_ignored(string? json) => Assert.Null(DiagramMap.Read(json));

    [Theory]
    [InlineData("0 0 40 20")]
    [InlineData("-12.5 -3 40.5 20.25")]
    [InlineData("0  0  40  20")]
    [InlineData("1e1 0 4e1 2e1")]
    public void A_view_box_is_four_numbers_with_a_positive_size(string viewBox) => Assert.NotNull(DiagramMap.Read(Map(viewBox)));

    /// <summary>The view box becomes an SVG attribute that scales the regions; a broken one would misplace or hide every link.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("0 0 40")]
    [InlineData("0 0 40 20 1")]
    [InlineData("0 0 0 20")]
    [InlineData("0 0 40 0")]
    [InlineData("0 0 -40 20")]
    [InlineData("0 0 40 -20")]
    [InlineData("0 0 NaN 20")]
    [InlineData("0 0 Infinity 20")]
    [InlineData("0 0 1e999 20")]
    [InlineData("NaN 0 40 20")]
    [InlineData("0 0 40,5 20")]
    [InlineData("0,0,40,20")]
    [InlineData("0 0 40px 20px")]
    [InlineData("a b c d")]
    public void Any_other_view_box_discards_the_map(string viewBox) => Assert.Null(DiagramMap.Read(Map(viewBox)));

    /// <summary>The editor writes the view box with a decimal point, whatever language the server runs in.</summary>
    [Fact]
    public void The_view_box_is_read_the_same_on_a_server_that_writes_decimals_with_a_comma()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.NotNull(DiagramMap.Read(Map("-0.5 -0.5 40.5 20.25")));
            Assert.Null(DiagramMap.Read(Map("0 0 40,5 20")));
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    private static string Map(string viewBox) =>
        System.Text.Json.JsonSerializer.Serialize(new { viewBox, links = new[] { new { href = "/room", shapes = new[] { new { d = "M 0 0 H 12 V 8 Z" } } } } });
}

using Deosrc.Tammi.UI.Workspaces;

namespace Deosrc.Tammi.UI.Tests.Workspaces;

public sealed class MarkdownNoteHtmlTests
{
    [Fact]
    public void RendersMarkdown()
    {
        var html = MarkdownNoteHtml.ToHtml("# Plan\n\n- [x] ~~Done~~\n\n| A |\n|---|\n| 1 |");

        Assert.Contains("<h1>Plan</h1>", html, StringComparison.Ordinal);
        Assert.Contains("type=\"checkbox\"", html, StringComparison.Ordinal);
        Assert.Contains("<del>Done</del>", html, StringComparison.Ordinal);
        Assert.Contains("<table>", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[site](https://example.com/a)", "<a href=\"https://example.com/a\">site</a>")]
    [InlineData("<https://example.com>", "<a href=\"https://example.com\">https://example.com</a>")]
    [InlineData("see https://example.com", "<a href=\"https://example.com\">https://example.com</a>")]
    [InlineData("<me@example.com>", "<a href=\"mailto:me@example.com\">me@example.com</a>")]
    public void KeepsWebAndMailLinks(string markdown, string expected)
    {
        Assert.Contains(expected, MarkdownNoteHtml.ToHtml(markdown), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[x](javascript:alert(1))")]
    [InlineData("[x](JavaScript:alert(1))")]
    [InlineData("[x](javascript&#58;alert(1))")]
    [InlineData("[x][r]\n\n[r]: javascript:alert(1)")]
    [InlineData("<javascript:alert(1)>")]
    [InlineData("[x](data:text/html;base64,PHNjcmlwdD4=)")]
    [InlineData("[x](file:///etc/passwd)")]
    [InlineData("[x](/settings)")]
    [InlineData("[x](#top)")]
    [InlineData("![x](javascript:alert(1))")]
    public void DropsOtherLinks(string markdown)
    {
        var html = MarkdownNoteHtml.ToHtml(markdown);

        Assert.DoesNotContain("<a ", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<img", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("<img src=x onerror=alert(1)>")]
    [InlineData("text <b onmouseover=alert(1)>bold</b>")]
    [InlineData("<iframe src=https://example.com></iframe>")]
    [InlineData("```\"><img src=x onerror=alert(1)>\ncode\n```")]
    [InlineData("[x](https://example.com \"\\\"><img src=x>\")")]
    public void ShowsRawHtmlAsText(string markdown)
    {
        var html = MarkdownNoteHtml.ToHtml(markdown);

        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<iframe", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<b ", html, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("# Title {onclick=alert(1)}")]
    [InlineData("[x](https://example.com){onclick=alert(1)}")]
    [InlineData("Text {onmouseover=alert(1)}")]
    public void DoesNotAddAttributes(string markdown)
    {
        var html = MarkdownNoteHtml.ToHtml(markdown);

        Assert.DoesNotContain(" onclick=\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" onmouseover=\"", html, StringComparison.Ordinal);
        Assert.Contains("alert(1)}", html, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowsImagesAsLinks()
    {
        var html = MarkdownNoteHtml.ToHtml("![A diagram](https://example.com/a.png) ![](https://example.com/b.png)");

        Assert.DoesNotContain("<img", html, StringComparison.Ordinal);
        Assert.Contains("<a href=\"https://example.com/a.png\">A diagram</a>", html, StringComparison.Ordinal);
        Assert.Contains("<a href=\"https://example.com/b.png\">https://example.com/b.png</a>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowsAnImageInALinkAsItsText()
    {
        var html = MarkdownNoteHtml.ToHtml("[![build](https://example.com/badge.svg)](https://example.com/ci)");

        Assert.Equal("<p><a href=\"https://example.com/ci\">build</a></p>\n", html);
    }

    [Fact]
    public void ShowsMarkdownTooDeeplyNestedToConvertAsWritten()
    {
        var html = MarkdownNoteHtml.ToHtml(new string('>', 10_000) + " <b>");

        Assert.StartsWith("<pre>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>", html, StringComparison.Ordinal);
    }
}

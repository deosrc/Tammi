using System.Net;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Deosrc.Tammi.UI.Workspaces;

/// <summary>
/// Turns a note's markdown into HTML that's safe to show in the app.
/// </summary>
/// <remarks>
/// A note can hold text pasted from anywhere, and the app's page can run code on the user's machine. So the pipeline has
/// only the extensions that are needed (notably not <c>UseAdvancedExtensions</c>, whose generic attributes can add any
/// HTML attribute, e.g. <c>onclick</c>), raw HTML is shown as text, only web and mail links stay links, and images are
/// shown as links, so showing a note loads nothing.
/// </remarks>
public static class MarkdownNoteHtml
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables()
        .UseTaskLists()
        .UseEmphasisExtras()
        .UseAutoLinks()
        .DisableHtml()
        .Build();

    /// <summary>
    /// Converts markdown to HTML. Markdown too deeply nested to convert is shown as it's written.
    /// </summary>
    public static string ToHtml(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        try
        {
            var document = Markdown.Parse(markdown, Pipeline);
            ShowImagesAsLinks(document);
            RemoveUnsafeLinks(document);
            return document.ToHtml(Pipeline);
        }
        catch (ArgumentException)
        {
            return $"<pre>{WebUtility.HtmlEncode(markdown)}</pre>";
        }
    }

    /// <summary>
    /// Whether a link can be followed: a full web or mail address. Anything else, e.g. <c>javascript:</c>, a file or a
    /// path relative to the app's own page, can't be.
    /// </summary>
    public static bool IsSafeLink(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeMailto);

    private static void ShowImagesAsLinks(MarkdownDocument document)
    {
        foreach (var image in document.Descendants<LinkInline>().Where(link => link.IsImage).ToList())
        {
            image.IsImage = false;
            if (image.FirstChild is null)
            {
                image.AppendChild(new LiteralInline(image.Url ?? string.Empty));
            }

            // A link can't hold another, so an image that's already in one (e.g. a badge) becomes its text.
            if (IsInLink(image))
            {
                Unwrap(image);
            }
        }
    }

    private static void RemoveUnsafeLinks(MarkdownDocument document)
    {
        foreach (var link in document.Descendants<LinkInline>().Where(link => !IsSafeLink(link.Url)).ToList())
        {
            Unwrap(link);
        }

        foreach (var link in document.Descendants<AutolinkInline>().ToList())
        {
            if (!IsSafeLink(link.IsEmail ? Uri.UriSchemeMailto + ':' + link.Url : link.Url))
            {
                link.ReplaceBy(new LiteralInline(link.Url));
            }
        }
    }

    private static bool IsInLink(Inline inline)
    {
        for (var parent = inline.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is LinkInline)
            {
                return true;
            }
        }

        return false;
    }

    // Replaces a link with what it holds.
    private static void Unwrap(LinkInline link)
    {
        while (link.FirstChild is { } child)
        {
            child.Remove();
            link.InsertBefore(child);
        }

        link.Remove();
    }
}

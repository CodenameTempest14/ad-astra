using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace AdAstra.Application.Assessments;

/// <summary>
/// Turns a question statement (teacher-written Markdown) into HTML that is safe to show to a student (P05-02, MASTER-PLAN §10).
/// Three rules, each with a test:
/// <list type="number">
/// <item>raw HTML in the text is shown as text, never as a tag (<c>DisableHtml</c>);</item>
/// <item>a link or autolink keeps only <c>http</c>, <c>https</c> and <c>mailto</c> targets (or an e-mail autolink); any other target (script, data, file, relative) drops the link and keeps its words;</item>
/// <item>images are not loaded (the app is offline and a student's machine must not fetch from anywhere); only the description is shown.</item>
/// </list>
/// Only the basic Markdown plus pipe tables are on: the "advanced" bundle also turns on attribute braces, which can add <c>onclick</c>.
/// </summary>
public static class StatementRenderer
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .DisableHtml()
        .UsePipeTables()
        .Build();

    private static readonly string[] SafeSchemes = ["http", "https", "mailto"];

    public static string ToHtml(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return "";

        var document = Markdown.Parse(markdown, Pipeline);
        foreach (var link in document.Descendants<LinkInline>().ToList())
        {
            if (link.IsImage || !IsSafe(link.Url)) link.ReplaceBy(new ContainerInline(), copyChildren: true);
        }
        // An autolink (<scheme:...>, <name@host>) is its own node type, so the loop above never sees it (s86 security
        // review: <javascript:...> became a live link). Same rule: an unsafe target keeps its words as plain text.
        foreach (var autolink in document.Descendants<AutolinkInline>().ToList())
        {
            if (!autolink.IsEmail && !IsSafe(autolink.Url)) autolink.ReplaceBy(new LiteralInline(autolink.Url ?? ""));
        }
        return document.ToHtml(Pipeline);
    }

    private static bool IsSafe(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        return Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) && SafeSchemes.Contains(uri.Scheme, StringComparer.OrdinalIgnoreCase);
    }
}

using AdAstra.Application.Assessments;
using Xunit;

namespace AdAstra.UnitTests.Assessments;

/// <summary>
/// P05-02: a question statement is Markdown written by a teacher and shown to students, so it must never become
/// active HTML. Raw HTML is shown as text, unsafe link schemes and images are dropped, ordinary Markdown works.
/// </summary>
[Trait("Category", "Fast")]
public sealed class StatementRendererTests
{
    [Fact]
    public void A_script_tag_is_not_rendered_as_an_element()
    {
        var html = StatementRenderer.ToHtml("Hello <script>alert(1)</script> world");
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;script&gt;", html);
    }

    [Theory]
    [InlineData("<img src=x onerror=alert(1)>")]
    [InlineData("<iframe src=\"https://example.invalid\"></iframe>")]
    [InlineData("<a href=\"javascript:alert(1)\" onclick=\"x()\">hi</a>")]
    [InlineData("<div onmouseover=\"x()\">hi</div>")]
    [InlineData("<style>body{display:none}</style>")]
    public void No_raw_html_tag_survives(string markdown)
    {
        var html = StatementRenderer.ToHtml(markdown);
        foreach (var tag in new[] { "<img", "<iframe", "<a ", "<div", "<style", "<script" })
            Assert.DoesNotContain(tag, html, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("[click](javascript:alert(1))")]
    [InlineData("[click](JaVaScRiPt:alert(1))")]
    [InlineData("[click](data:text/html;base64,PHNjcmlwdD4=)")]
    [InlineData("[click](vbscript:x)")]
    [InlineData("[click](file:///C:/secret.txt)")]
    [InlineData("[click](/relative/path)")]
    public void A_link_with_an_unsafe_target_keeps_its_words_but_loses_the_link(string markdown)
    {
        var html = StatementRenderer.ToHtml(markdown);
        Assert.DoesNotContain("<a", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("href", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("click", html);
    }

    // s86 /security-review: a CommonMark autolink (<scheme:...>) is its own node type, not a LinkInline, so the scheme
    // filter above never saw it and <javascript:...> became a live link shown through MarkupString.
    [Theory]
    [InlineData("<javascript:alert(1)>", "alert(1)")]
    [InlineData("<JaVaScRiPt:alert(1)>", "alert(1)")]
    [InlineData("<vbscript:x>", "vbscript:x")]
    [InlineData("<data:text/html;base64,PHNjcmlwdD4=>", "PHNjcmlwdD4=")]
    [InlineData("<file:///C:/secret.txt>", "secret.txt")]
    public void An_autolink_with_an_unsafe_target_keeps_its_words_but_loses_the_link(string markdown, string words)
    {
        var html = StatementRenderer.ToHtml(markdown);
        Assert.DoesNotContain("<a", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("href", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(words, html);
    }

    [Fact]
    public void A_web_or_mail_autolink_stays_a_link()
    {
        var html = StatementRenderer.ToHtml("See <https://example.invalid/a> or <teacher@example.invalid>.");
        Assert.Contains("href=\"https://example.invalid/a\"", html);
        Assert.Contains("href=\"mailto:teacher@example.invalid\"", html);
    }

    [Fact]
    public void A_web_or_mail_link_stays_a_link()
    {
        var html = StatementRenderer.ToHtml("[docs](https://example.invalid/a) and [me](mailto:teacher@example.invalid)");
        Assert.Contains("href=\"https://example.invalid/a\"", html);
        Assert.Contains("href=\"mailto:teacher@example.invalid\"", html);
    }

    [Fact]
    public void An_image_is_not_loaded_only_its_description_is_shown()
    {
        var html = StatementRenderer.ToHtml("![a diagram](https://example.invalid/x.png)");
        Assert.DoesNotContain("<img", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("example.invalid", html);
        Assert.Contains("a diagram", html);
    }

    [Fact]
    public void Attribute_braces_are_text_not_attributes()
    {
        var html = StatementRenderer.ToHtml("# Heading {onclick=\"x()\"}");
        Assert.DoesNotContain("onclick=\"x()\">", html);
        Assert.StartsWith("<h1>", html);
    }

    [Fact]
    public void Ordinary_markdown_is_rendered_and_code_is_escaped()
    {
        var html = StatementRenderer.ToHtml("**Input:** two numbers\n\n```c\nif (a < b && c > d) {}\n```\n\n- one\n- two");
        Assert.Contains("<strong>Input:</strong>", html);
        Assert.Contains("<li>one</li>", html);
        Assert.Contains("a &lt; b &amp;&amp; c &gt; d", html);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Nothing_renders_as_nothing(string? markdown) => Assert.Equal("", StatementRenderer.ToHtml(markdown));
}

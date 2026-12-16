using Content.Shared._WG.TitleScreen;
using NUnit.Framework;
using Robust.Shared.Utility;

namespace Content.Tests._WG.TitleScreen;

/// <summary>Pull request Markdown comes out as valid game markup, and the How to test section can be found.</summary>
[TestFixture]
[TestOf(typeof(WGMarkdown))]
public sealed class WGMarkdownTest
{
    private const string Body = """
        ## About the PR
        <!-- What did you change? -->

        Adds **bold**, *italic* and `code` to the [lobby](https://example.com), keeping snake_case_names.

        - [x] done item
        - [ ] open item
          - nested
        1. first

        > a quote

        | A | B |
        |---|:-:|
        | 1 | [2] |

        ```cs
        var x = list[0];
        ```

        ## How to test
        <!-- Describe the way it can be tested -->
        1. Join the lobby.
        2. Open the panel.

        ## Breaking changes
        None.
        """;

    [Test]
    public void OutputParses()
    {
        var markup = WGMarkdown.ToMarkup(Body);
        Assert.DoesNotThrow(() => FormattedMessage.FromMarkupOrThrow(markup), markup);
    }

    [Test]
    public void Converts()
    {
        var markup = WGMarkdown.ToMarkup(Body);
        Assert.Multiple(() =>
        {
            Assert.That(markup, Does.Contain("[head=2]About the PR[/head]"));
            Assert.That(markup, Does.Contain("[bold]bold[/bold]"));
            Assert.That(markup, Does.Contain("[italic]italic[/italic]"));
            Assert.That(markup, Does.Contain("[mono][color=#e5c25b]code[/color][/mono]"));
            Assert.That(markup, Does.Contain("[color=#56d4dc]lobby[/color]"));
            Assert.That(markup, Does.Not.Contain("https://example.com"));
            Assert.That(markup, Does.Contain("snake_case_names"));
            Assert.That(markup, Does.Contain("• "));
            Assert.That(markup, Does.Contain("1. first"));
            Assert.That(markup, Does.Contain("[italic]a quote[/italic]"));
            Assert.That(markup, Does.Contain("var x = list\\[0];"));
            Assert.That(markup, Does.Contain("\\[2]"));
            Assert.That(markup, Does.Not.Contain("What did you change"));
            Assert.That(markup, Does.Not.Contain("|---|"));
        });
    }

    [TestCase("plain [text] with \\ backslash")]
    [TestCase("**unclosed bold and *mixed** italic*")]
    [TestCase("<details><summary>More</summary>hidden</details> a < b")]
    [TestCase("![screenshot](https://example.com/a.png)")]
    [TestCase("```\nnever closed")]
    [TestCase("")]
    public void AnythingParses(string markdown)
    {
        Assert.DoesNotThrow(() => FormattedMessage.FromMarkupOrThrow(WGMarkdown.ToMarkup(markdown)));
    }

    [Test]
    public void HtmlIsDropped()
    {
        var markup = WGMarkdown.ToMarkup("<details><summary>More</summary>hidden</details> a < b");
        Assert.That(markup, Is.EqualTo("Morehidden a < b"));
    }

    [Test]
    public void FindsHowToTest()
    {
        var section = WGMarkdown.Section(Body, "How to Test");
        Assert.That(section, Is.EqualTo("1. Join the lobby.\n2. Open the panel."));
    }

    [Test]
    public void BoldLineCountsAsHeading()
    {
        Assert.That(WGMarkdown.Section("**How to test:**\nClick it.\n\n**Changelog**\nx", "How to test"),
            Is.EqualTo("Click it."));
    }

    [Test]
    public void FencesCloseOnlyOnTheirOwnFence()
    {
        var markup = WGMarkdown.ToMarkup("````md\n```\n# not a heading\n```\n````\n~~~\n**not bold**\n~~~ trailing\n~~~\nafter");
        Assert.Multiple(() =>
        {
            Assert.That(markup, Does.Not.Contain("[head="), "a shorter fence inside a longer one doesn't close it");
            Assert.That(markup, Does.Contain("[mono][color=#e5c25b]```[/color][/mono]"));
            Assert.That(markup, Does.Not.Contain("[bold]"), "tilde fences hold code too");
            Assert.That(markup, Does.Contain("~~~ trailing"), "a fence with text after it doesn't close the block");
            Assert.That(markup, Does.EndWith("after"));
        });
    }

    [Test]
    public void SectionKeepsFencedHashes()
    {
        var section = WGMarkdown.Section("## How to test\n```sh\n# build\necho ok\n```\n## Next\nx", "How to test");
        Assert.That(section, Is.EqualTo("```sh\n# build\necho ok\n```"));
    }

    [Test]
    public void CodeSpansAndAutolinksSurviveTagStripping()
    {
        var markup = WGMarkdown.ToMarkup("Uses `List<T>` and <https://example.com/a>, not <b>tags</b>.");
        Assert.Multiple(() =>
        {
            Assert.That(markup, Does.Contain("[mono][color=#e5c25b]List<T>[/color][/mono]"));
            Assert.That(markup, Does.Contain("https://example.com/a"));
            Assert.That(markup, Does.Contain("not tags."));
        });
        Assert.That(WGMarkdown.Section("## How to test\n`<Enter>`\n", "How to test"), Is.EqualTo("`<Enter>`"),
            "a section of only a code span isn't empty");
    }

    /// <summary>A comment marker shown as an example in code stays, and doesn't swallow the sections after it.</summary>
    [Test]
    public void CommentMarkersInCodeStay()
    {
        var fenced = "## About\n```html\n<!-- an example\n```\n## How to test\nDo it.";
        Assert.That(WGMarkdown.Section(fenced, "How to test"), Is.EqualTo("Do it."));
        Assert.That(WGMarkdown.ToMarkup(fenced), Does.Contain("<!-- an example"));

        var inline = "Start with `<!--` to hide a line.\n## How to test\nDo it.";
        Assert.That(WGMarkdown.Section(inline, "How to test"), Is.EqualTo("Do it."));
        Assert.That(WGMarkdown.ToMarkup(inline), Does.Contain("<!--"));

        // A span opened with several backticks closes only on as many, so its marker is code too.
        var doubled = "Use ``<!--``.\n## How to test\nDo it.";
        Assert.That(WGMarkdown.Section(doubled, "How to test"), Is.EqualTo("Do it."));
        Assert.That(WGMarkdown.ToMarkup(doubled), Does.Contain("[mono][color=#e5c25b]<!--[/color][/mono]"));
        Assert.That(WGMarkdown.ToMarkup("Run `` a`b `` now"), Does.Contain("[mono][color=#e5c25b]a`b[/color][/mono]"));

        // A code span can run onto the next line of its paragraph; a marker on that line is still code.
        var wrapped = "Use `example\n<!--`.\n## How to test\nDo it.";
        Assert.That(WGMarkdown.Section(wrapped, "How to test"), Is.EqualTo("Do it."));
        // A lone backtick with no closer in its paragraph is just a backtick, and a comment after it still goes.
        Assert.That(WGMarkdown.ToMarkup("It's 5` long <!-- note -->\n\nNext `one`"), Does.Not.Contain("note"));

        // A heading ends the paragraph, so a backtick left open before it can't pair with one after it.
        var stray = "Intro `unclosed\n## How to test\n<!-- private template note -->\nRun `client`.";
        Assert.That(WGMarkdown.ToMarkup(stray), Does.Not.Contain("private template note"));
        Assert.That(WGMarkdown.Section(stray, "How to test"), Is.EqualTo("Run `client`."));

        // A real comment outside code still goes, across lines too.
        Assert.That(WGMarkdown.ToMarkup("Keep <!-- drop\nthis --> me"), Is.EqualTo("Keep\nme").Or.EqualTo("Keep \n me"));
    }

    [Test]
    public void MissingOrEmptySection()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGMarkdown.Section("## About\ntext", "How to test"), Is.Null);
            Assert.That(WGMarkdown.Section("## How to test\n<!-- fill in -->\n## Next\n", "How to test"), Is.Null);
        });
    }
}

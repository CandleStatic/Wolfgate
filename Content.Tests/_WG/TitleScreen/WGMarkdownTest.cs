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
    public void MissingOrEmptySection()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGMarkdown.Section("## About\ntext", "How to test"), Is.Null);
            Assert.That(WGMarkdown.Section("## How to test\n<!-- fill in -->\n## Next\n", "How to test"), Is.Null);
        });
    }
}

using System;
using System.Linq;
using Content.Shared._WG.ChatFormatting;
using NUnit.Framework;

namespace Content.Tests._WG.ChatFormatting;

/// <summary>Typed style tags come off a message and become a colour for each character.</summary>
[TestFixture]
[TestOf(typeof(WGChatStyle))]
public sealed class WGChatStyleTest
{
    private const int Red = 0xFF0000;
    private const int Blue = 0x0000FF;
    private const int None = WGStyledText.None;

    [Test]
    [TestCase("[color=red]hi[/color]", "hi", "a name")]
    [TestCase("[color=#ff0000]hi[/color]", "hi", "hex")]
    [TestCase("[color=#f00]hi[/color]", "hi", "short hex")]
    [TestCase("[COLOR = \"Red\" ]hi[/Color]", "hi", "case, spaces and quotes")]
    [TestCase("[color=#ff000000]hi[/color]", "hi", "opacity is dropped")]
    [TestCase("[color=red]hi", "hi", "left open")]
    public void ColorsTheWordsInside(string typed, string words, string reason)
    {
        var parsed = WGChatStyle.Parse(typed);
        Assert.Multiple(() =>
        {
            Assert.That(parsed.Text, Is.EqualTo(words), reason);
            Assert.That(parsed.Colors, Is.EqualTo(new[] { Red, Red }), reason);
        });
    }

    [Test]
    [TestCase("plain words")]
    [TestCase("[OOC chat")]
    [TestCase("[font size=40]big[/font]")]
    [TestCase("[color=notacolor]x")]
    [TestCase("[color]x")]
    [TestCase("[gradient=red]x")]
    [TestCase("[gradient=red,red,red,red,red,red,red,red,red]x")]
    [TestCase("[wgstyle=\"1:ff0000\"]x[/wgstyle]")]
    [TestCase(@"\[color=red]x")]
    public void AnythingElseIsLeftInTheWords(string typed)
    {
        var parsed = WGChatStyle.Parse(typed);
        Assert.Multiple(() =>
        {
            Assert.That(parsed.Text, Is.EqualTo(typed));
            Assert.That(parsed.Colors, Is.Null);
        });
    }

    [Test]
    public void TheInnermostTagWins()
    {
        var parsed = WGChatStyle.Parse("a[color=red]b[color=blue]c[/color]d[/color]e[/color]");
        Assert.Multiple(() =>
        {
            Assert.That(parsed.Text, Is.EqualTo("abcde"), "A close tag with nothing to close is dropped.");
            Assert.That(parsed.Colors, Is.EqualTo(new[] { None, Red, Blue, Red, None }));
        });
    }

    [Test]
    public void AGradientRunsFromItsFirstColorToItsLast()
    {
        var parsed = WGChatStyle.Parse("[gradient=#000000,#ff0000,#0000ff]abcde[/gradient]");
        Assert.That(parsed.Colors, Is.EqualTo(new[] { 0x000000, 0x800000, Red, 0x800080, Blue }));
    }

    [Test]
    public void TagsWithNoWordsLeaveNothing()
    {
        var parsed = WGChatStyle.Parse("[color=red][/color]");
        Assert.Multiple(() =>
        {
            Assert.That(parsed.Text, Is.Empty);
            Assert.That(parsed.Colors, Is.Null);
        });
    }

    [Test]
    [TestCase("[color=red]hi", 11)]
    [TestCase("[color=red][gradient=red,blue]hi", 30)]
    [TestCase("[hi", 0)]
    [TestCase("hi [color=red]", 0)]
    [TestCase("", 0)]
    public void LeadingTagsAreMeasured(string typed, int expected)
    {
        Assert.That(WGChatStyle.LeadingTags(typed), Is.EqualTo(expected));
    }

    [Test]
    [TestCase("[color=red hi", true)]
    [TestCase("[color=notacolor]hi", true)]
    [TestCase("[/gradient", false)]
    [TestCase("[/gradient]hi", true)]
    [TestCase("[color me impressed", false)]
    [TestCase("[hi", false)]
    [TestCase("hi", false)]
    public void AnUnfinishedTagIsStillSeenAsOne(string typed, bool expected)
    {
        Assert.That(WGChatStyle.OpensLikeTag(typed), Is.EqualTo(expected));
    }
}

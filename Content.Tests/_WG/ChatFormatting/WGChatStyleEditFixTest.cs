using System.Globalization;
using System.Linq;
using Content.Shared._WG.ChatFormatting;
using Content.Shared._WG.ChatInput;
using Content.Shared._WG.EmoteSpeech;
using NUnit.Framework;

namespace Content.Tests._WG.ChatFormatting;

/// <summary>Edge cases of the style buttons, the parser and palettes that review turned up.</summary>
[TestFixture]
[TestOf(typeof(WGChatStyleEdit))]
public sealed class WGChatStyleEditFixTest
{
    private static string Show(WGChatFormatResult result)
    {
        return result.Text.Insert(result.SelectionEnd, "}").Insert(result.SelectionStart, "{");
    }

    /// <summary>Two separate colours selected together are recoloured as one, not taken for a single pair.</summary>
    [Test]
    public void TwoPairsAreNotOne()
    {
        const string text = "[color=red]a[/color] [color=blue]b[/color]";
        var result = WGChatStyleEdit.Toggle(text, 11, text.Length - 8, WGChatStyle.ColorTag, "green");
        var shown = WGChatStyle.Parse(result.Text);
        Assert.Multiple(() =>
        {
            Assert.That(shown.Text, Is.EqualTo("a b"), result.Text);
            Assert.That(shown.Styles, Is.All.EqualTo(WGCharStyle.Colored(0x008000)), result.Text);
            Assert.That(Show(result), Does.Contain("{a b}"));
        });
    }

    /// <summary>A tag a backslash escapes stays text when the colour around it comes off.</summary>
    [Test]
    public void AnEscapedTagIsText()
    {
        const string text = @"\[color=red]hi[/color]";
        var result = WGChatStyleEdit.Remove(text, 12, 14, colors: true);
        Assert.That(result.Text, Does.StartWith(@"\[color=red]hi"), "The escaped tag and the text after it stay.");
    }

    /// <summary>A selection that ends inside a tag takes in the whole tag, so none is cut in two.</summary>
    [Test]
    public void ATagIsNeverCut()
    {
        const string text = "[color=red]a[/color]";
        var result = WGChatStyleEdit.Toggle(text, 11, 15, WGChatStyle.ColorTag, "green");
        Assert.That(WGChatStyle.Parse(result.Text).Text, Is.EqualTo("a"), result.Text);
    }

    /// <summary>A tag name with no value can be left unfinished and is still not OOC; an unknown name still is.</summary>
    [Test]
    [TestCase("[wave listen", true)]
    [TestCase("[rainbow", true)]
    [TestCase("[color me impressed", false)]
    [TestCase("[waves at you", false)]
    public void UnfinishedMotionTags(string typed, bool expected)
    {
        Assert.That(WGChatStyle.OpensLikeTag(typed), Is.EqualTo(expected));
    }

    /// <summary>Tags with spaces between them all count as the start of the message.</summary>
    [Test]
    public void SpacesBetweenLeadingTags()
    {
        Assert.That(WGChatStyle.LeadingTags("[shake] [wave]  hi"), Is.EqualTo(14));
    }

    /// <summary>With no motion allowed, nothing moves, spaces included.</summary>
    [Test]
    public void ZeroMotionStillsSpaces()
    {
        var limited = WGChatStyle.LimitMotion(WGChatStyle.Parse("[wave]a b"), 0);
        Assert.That(limited.Styles!.All(style => !style.Moves), Is.True);
    }

    /// <summary>Parts of one message share the motion budget.</summary>
    [Test]
    public void TheBudgetIsShared()
    {
        var budget = 3;
        var first = WGChatStyle.LimitMotion(WGChatStyle.Parse("[wave]ab"), ref budget);
        var second = WGChatStyle.LimitMotion(WGChatStyle.Parse("[wave]cd"), ref budget);
        Assert.Multiple(() =>
        {
            Assert.That(first.Styles![1].Moves, Is.True);
            Assert.That(second.Styles![0].Moves, Is.True);
            Assert.That(second.Styles[1].Moves, Is.False);
        });
    }

    /// <summary>Colour names read the same whatever the culture.</summary>
    [Test]
    public void NamesIgnoreTheCulture()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            Assert.That(WGChatStyle.Parse("[color=WHITE]hi").Styles, Is.Not.Null);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    /// <summary>Each part of an emote says where it starts, so a quote inside speech is styled as itself.</summary>
    [Test]
    public void EmoteSegmentsKnowWhereTheyStart()
    {
        var segments = WGEmoteSpeechParser.Split("nods. ““hi”");
        Assert.Multiple(() =>
        {
            Assert.That(segments[1].Spoken, Is.True);
            Assert.That(segments[1].Text, Is.EqualTo("“hi"));
            Assert.That(segments[1].Start, Is.EqualTo(7));
        });
    }

    /// <summary>A long paste is read whole, so it can be merged with what is saved before the limit applies.</summary>
    [Test]
    public void PastesCanBeReadWhole()
    {
        var text = string.Join("\n", Enumerable.Range(0, 20).Select(i => $"P{i}: red"));
        Assert.That(WGChatPalette.ReadAll(text, int.MaxValue), Has.Count.EqualTo(20));
    }
}

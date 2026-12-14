using System.Linq;
using System.Text;
using Content.Client._WG.ChatFormatting;
using Content.Shared._WG.ChatFilters;
using Content.Shared._WG.ChatFormatting;
using NUnit.Framework;
using Robust.Client.Graphics;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.Tests._WG.ChatFormatting;

/// <summary>Typed colours are drawn on the right characters and leave the chat's own colours alone.</summary>
[TestFixture]
[TestOf(typeof(WGStyleFont))]
public sealed class WGStyleFontTest
{
    private static readonly Color Plain = Color.White;

    [Test]
    public void EachCharacterTakesItsColor()
    {
        // The emoji is two characters, so the colour after it is the fourth.
        var words = WGChatStyle.Parse("a[color=#ff0000]\U0001F3B8[/color][color=#0000ff]b[/color]c");
        var font = new WGStyleFont(new DummyFont(), WGStyleTag.Read(WGChatStyleWire.Encode(words.Styles!), false), Plain);
        var drawn = words.Text.EnumerateRunes().Select(rune => font.Next(rune, Plain).Color).ToArray();

        Assert.That(drawn, Is.EqualTo(new[] { Plain, Color.FromHex("#ff0000"), Color.FromHex("#0000ff"), Plain }));
    }

    [Test]
    public void AHighlightWinsAndAFadeIsKept()
    {
        var faded = Plain.WithAlpha(0.5f);
        var font = new WGStyleFont(new DummyFont(), WGStyleTag.Read("9:ff0000", false), faded);
        var rune = new Rune('x');

        Assert.Multiple(() =>
        {
            Assert.That(font.Next(rune, faded).Color, Is.EqualTo(Color.FromHex("#ff0000").WithAlpha(0.5f)));
            Assert.That(font.Next(rune, Color.Yellow).Color, Is.EqualTo(Color.Yellow), "A filter's highlight wins.");
        });
    }

    [Test]
    public void LettersOnlyMoveWhenAskedTo()
    {
        var styles = WGStyleTag.Read("1w,1r,40x", false);
        var still = new WGStyleFont(new DummyFont(), styles, Plain);
        var moving = new WGStyleFont(new DummyFont(), styles, Plain, 1f);
        var later = new WGStyleFont(new DummyFont(), styles, Plain, 2f);
        var rune = new Rune('e');

        Assert.Multiple(() =>
        {
            Assert.That(still.Next(rune, Plain).Offset.Length(), Is.Zero);
            Assert.That(moving.Next(rune, Plain).Offset.Length(), Is.GreaterThan(0f));
            later.Next(rune, Plain);

            var fixedColor = still.Next(rune, Plain).Color;
            Assert.That(fixedColor, Is.Not.EqualTo(Plain), "A still rainbow has its colours.");
            Assert.That(moving.Next(rune, Plain).Color, Is.Not.EqualTo(later.Next(rune, Plain).Color), "A moving one drifts.");

            var scrambled = Enumerable.Range(0, 40).Count(_ => moving.Next(rune, Plain).Rune != rune);
            Assert.That(scrambled, Is.InRange(1, 20), "Some letters flicker and most can be read.");
            Assert.That(Enumerable.Range(0, 40).All(_ => still.Next(rune, Plain).Rune == rune));
        });
    }

    [Test]
    public void AFilterFindsAWordColoredLetterByLetter()
    {
        var markup = WGChatEmphasis.Safe(WGChatStyle.Parse("is that [color=red]A[/color][color=green]d[/color][color=blue]a[/color]?"));
        var lit = new WGChatFilterMatcher(new[] { "Ada" }).Highlight(markup, Color.Yellow);

        Assert.That(WGChatFilterMatcher.IsHit(FormattedMessage.FromMarkupOrThrow(lit)), Is.True);
    }
}

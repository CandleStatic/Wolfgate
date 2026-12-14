using System;
using System.Linq;
using Content.Shared._WG.ChatFormatting;
using NUnit.Framework;
using Robust.Shared.Utility;

namespace Content.Tests._WG.ChatFormatting;

/// <summary>Styled words go out as one tag that holds them whole, and come back with the colours they had.</summary>
[TestFixture]
[TestOf(typeof(WGChatStyleWire))]
public sealed class WGChatStyleWireTest
{
    private static string Safe(string typed, bool italic = false)
    {
        return WGChatEmphasis.Safe(WGChatStyle.Parse(typed), italic);
    }

    [Test]
    [TestCase("a [color=red]b c[/color] d", "[wgstyle=\"2,3:ff0000,2\"]a b c d[/wgstyle]", "one colour")]
    [TestCase("[color=red]l[/color][color=red]a[/color]", "[wgstyle=\"2:ff0000\"]la[/wgstyle]", "neighbours join")]
    [TestCase("[color=red]a +b+[/color]", "[wgstyle=\"2:ff0000\"]a [/wgstyle][bold][wgstyle=\"1:ff0000\"]b[/wgstyle][/bold]", "emphasis goes outside")]
    [TestCase("+a+ [color=red]b[/color]", "[bold]a[/bold][wgstyle=\"1,1:ff0000\"] b[/wgstyle]", "unstyled emphasis has no tag")]
    [TestCase("[color=red][x[/color]", "[wgstyle=\"2:ff0000\"]\\[x[/wgstyle]", "the words are still escaped")]
    [TestCase("plain", "plain", "nothing styled")]
    public void StyledWordsAreWrittenAsOneTag(string typed, string expected, string reason)
    {
        Assert.That(Safe(typed), Is.EqualTo(expected), reason);
    }

    [Test]
    public void ColorsComeBackAsTheyWere()
    {
        var random = new Random(20261215);
        var parsed = WGChatStyle.Parse("[gradient=#ff0000,#ffff00,#00ff88,#2200ff]" + new string('x', 700) + "[/gradient]").Colors!;
        var mixed = Enumerable.Range(0, 400).Select(_ => random.Next(4) == 0 ? -1 : random.Next(0x1000000));
        foreach (var colors in new[] { parsed, mixed.ToArray(), parsed.Concat(mixed).Concat(parsed).ToArray() })
        {
            var back = WGChatStyleWire.Decode(WGChatStyleWire.Encode(colors));
            Assert.That(back, Has.Length.EqualTo(colors.Length));
            for (var i = 0; i < colors.Length; i++)
            {
                Assert.That(back[i] < 0, Is.EqualTo(colors[i] < 0), $"Character {i}");
                for (var shift = 0; shift <= 16 && colors[i] >= 0; shift += 8)
                {
                    Assert.That(Math.Abs((back[i] >> shift & 0xFF) - (colors[i] >> shift & 0xFF)), Is.LessThanOrEqualTo(1), $"Character {i}");
                }
            }
        }
    }

    [Test]
    public void ALongGradientStaysSmall()
    {
        var sent = Safe("[gradient=red,yellow,blue]" + new string('x', 4900) + "[/gradient]");
        Assert.That(sent, Has.Length.LessThan(4900 * 2));
    }

    [Test]
    [TestCase("")]
    [TestCase("x")]
    [TestCase("-5:ff0000")]
    [TestCase("3:nothex")]
    [TestCase("2147483647:ff0000")]
    [TestCase("3:ff0000:0000ff:00ff00")]
    public void UnreadableRunsColorNothing(string runs)
    {
        Assert.That(WGChatStyleWire.Decode(runs), Is.Empty);
    }

    [Test]
    [TestCase("[color=red]+loud+ |soft| ^small^[/color] [x] \\", false)]
    [TestCase("+a [color=red]|b+ c|[/color] ^d", true)]
    [TestCase("~~[color=#123]~+ ~~ +~[/color]~~|~", false)]
    public void TheMarkupAlwaysParsesToTheWords(string typed, bool italic)
    {
        var words = WGChatEmphasis.Safe(WGChatStyle.Parse(typed).Text, italic);
        var expected = FormattedMessage.FromMarkupOrThrow(words).ToString();
        var styled = Safe(typed, italic);
        Assert.Multiple(() =>
        {
            Assert.That(FormattedMessage.FromMarkupOrThrow(styled).ToString(), Is.EqualTo(expected));
            Assert.That(FormattedMessage.FromMarkupOrThrow(WGChatStyleWire.Strip(styled)).ToString(), Is.EqualTo(expected));
            Assert.That(WGChatStyleWire.Strip(styled), Does.Not.Contain(WGChatStyleWire.TagName));
        });
    }

    [Test]
    public void StrippingLeavesATypedTagAlone()
    {
        const string typed = "\\[wgstyle=\"1\"]x\\[/wgstyle]";
        Assert.That(WGChatStyleWire.Strip(typed), Is.EqualTo(typed));
    }

    [Test]
    public void LaterLinesOfAStyledMessageAreIndented()
    {
        var styled = FormattedMessage.FromMarkupOrThrow(Safe("waves\n[color=red]fake[/color]", italic: true)).ToString();
        var plain = FormattedMessage.FromMarkupOrThrow(Safe("waves\nfine", italic: true)).ToString();
        Assert.Multiple(() =>
        {
            Assert.That(styled, Is.EqualTo($"waves\n{WGChatEmphasis.LineIndent}fake"));
            Assert.That(plain, Is.EqualTo("waves\nfine"));
        });
    }

    [Test]
    [TestCase(0x000000)]
    [TestCase(0x0000FF)]
    [TestCase(0x8F4A4B)]
    [TestCase(0xFFFF00)]
    public void DarkColorsAreBrightenedUntilReadable(int color)
    {
        const int background = 0x2B2B2B;
        var shown = WGChatContrast.Brighten(color, background);
        Assert.Multiple(() =>
        {
            Assert.That(WGChatContrast.Ratio(shown, background), Is.GreaterThanOrEqualTo(WGChatContrast.Readable - 0.05f));
            if (WGChatContrast.Ratio(color, background) >= WGChatContrast.Readable)
                Assert.That(shown, Is.EqualTo(color), "A readable colour is left alone.");
        });
    }
}

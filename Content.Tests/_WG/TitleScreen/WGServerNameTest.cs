using Content.Shared._WG.TitleScreen;
using NUnit.Framework;

namespace Content.Tests._WG.TitleScreen;

/// <summary>Hub tags come off the front of the server name, and nothing else does.</summary>
[TestFixture]
[TestOf(typeof(WGServerName))]
public sealed class WGServerNameTest
{
    [TestCase("[EN][MRP][18+][PvPvE] Wolfgate", "Wolfgate")]
    [TestCase("  [EN] [MRP]  Wolfgate  ", "Wolfgate")]
    [TestCase("Wolfgate", "Wolfgate")]
    [TestCase("Wolfgate [Test]", "Wolfgate [Test]")]
    [TestCase("[EN][MRP]", "[EN][MRP]")]
    [TestCase("[unclosed Wolfgate", "[unclosed Wolfgate")]
    [TestCase("", "")]
    public void Clean(string name, string expected)
    {
        Assert.That(WGServerName.Clean(name), Is.EqualTo(expected));
    }
}

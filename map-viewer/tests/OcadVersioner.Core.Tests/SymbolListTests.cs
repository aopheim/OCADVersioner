using NUnit.Framework;

using OcadVersioner.Core;

namespace OcadVersioner.Core.Tests;

/// <summary>
/// What the symbol filter's list shows and what its buttons do, worked out here
/// so the page only draws it.
/// </summary>
[TestFixture]
public sealed class SymbolListTests
{
    private static readonly SymbolChange Contour = Symbol(101000, "Contour", added: 1);
    private static readonly SymbolChange IndexContour = Symbol(102000, "Index contour");
    private static readonly SymbolChange Knoll = Symbol(109000, "Small knoll", definitionChanged: true);
    private static readonly SymbolChange Boulder = Symbol(204000, "Boulder", removed: 1);
    private static readonly SymbolChange KarisBoulder = Symbol(204002, "Boulder, Kari's");
    private static readonly SymbolChange OpenLand = Symbol(401000, "Open land");
    private static readonly SymbolChange Building = Symbol(521000, "Building", added: 2, removed: 2);

    private static readonly SymbolChange[] All = [Contour, IndexContour, Knoll, Boulder, KarisBoulder, OpenLand, Building];

    [TestCase(101000, "101.000")]
    [TestCase(204002, "204.002")]
    [TestCase(1001500, "1001.500")]
    [TestCase(5, "0.005")]
    public void NumbersAreShownAsOcadShowsThem(int number, string shown)
        => Assert.That(SymbolList.Display(number), Is.EqualTo(shown));

    [TestCase(101000, 1)]
    [TestCase(109000, 1)]
    [TestCase(204002, 2)]
    [TestCase(301000, 3)]
    [TestCase(418000, 4)]
    [TestCase(521000, 5)]
    [TestCase(601000, 6)]
    [TestCase(701000, 7)]
    [TestCase(999999, 9)]
    public void TheCategoryIsTheHundredsOfTheSymbolNumber(int number, int category)
        => Assert.That(SymbolList.Category(number), Is.EqualTo(category));

    [TestCase(5)]
    [TestCase(99000)]
    [TestCase(1001000)]
    public void NumbersOutsideTheIsomRangeAreOther(int number)
        => Assert.That(SymbolList.Category(number), Is.EqualTo(SymbolList.Other));

    [Test]
    public void ChangedOnlyHidesUntouchedSymbols()
        => Assert.That(Numbers(SymbolList.Visible(All, query: "", changedOnly: true, selected: [])),
                       Is.EqualTo(new[] { 101000, 109000, 204000, 521000 }));

    [Test]
    public void AChosenSymbolStaysInTheListEvenWhenUntouched()
        // Otherwise switching on "changed only" would hide part of what the overlay shows.
        => Assert.That(Numbers(SymbolList.Visible(All, query: "", changedOnly: true, selected: [401000])),
                       Is.EqualTo(new[] { 101000, 109000, 204000, 401000, 521000 }));

    [Test]
    public void EverythingIsListedWhenNotOnlyChanged()
        => Assert.That(SymbolList.Visible(All, query: "", changedOnly: false, selected: []), Is.EqualTo(All));

    [TestCase("contour", new[] { 101000, 102000 })]
    [TestCase("BOULDER", new[] { 204000, 204002 })]
    [TestCase("204", new[] { 204000, 204002 })]
    [TestCase("204.002", new[] { 204002 })]
    [TestCase("  knoll ", new[] { 109000 })]
    [TestCase("nothing like it", new int[0])]
    public void SearchMatchesNumberOrName(string query, int[] expected)
        => Assert.That(Numbers(SymbolList.Visible(All, query, changedOnly: false, selected: [])), Is.EqualTo(expected));

    [Test]
    public void CategoriesAreListedOnceInOrderWithWhatChangedInThem()
    {
        IReadOnlyList<SymbolCategory> categories = SymbolList.Categories(All);

        Assert.That(categories.Select(c => (c.Number, c.Symbols, c.Changed)), Is.EqualTo(new[] {
            (1, 3, 2),   // contour and knoll changed, index contour did not
            (2, 2, 1),
            (4, 1, 0),
            (5, 1, 1),
        }));
    }

    [Test]
    public void ACategoryButtonChoosesEverySymbolInIt()
        => Assert.That(SymbolList.ToggleCategory(All, selected: [401000], category: 2),
                       Is.EquivalentTo(new[] { 401000, 204000, 204002 }));

    [Test]
    public void ACategoryButtonCompletesAPartlyChosenCategory()
        => Assert.That(SymbolList.ToggleCategory(All, selected: [204000], category: 2),
                       Is.EquivalentTo(new[] { 204000, 204002 }));

    [Test]
    public void ACategoryButtonOnAWhollyChosenCategoryLetsItGo()
        => Assert.That(SymbolList.ToggleCategory(All, selected: [204000, 204002, 401000], category: 2),
                       Is.EquivalentTo(new[] { 401000 }));

    [Test]
    public void ACategoryIsChosenWhenAllItsSymbolsAre()
        => Assert.Multiple(() => {
            Assert.That(SymbolList.IsChosen(All, selected: [204000, 204002], category: 2), Is.EqualTo(true));
            Assert.That(SymbolList.IsChosen(All, selected: [204000], category: 2), Is.Null, "partly");
            Assert.That(SymbolList.IsChosen(All, selected: [], category: 2), Is.EqualTo(false));
        });

    private static int[] Numbers(IEnumerable<SymbolChange> symbols) => [.. symbols.Select(s => s.Number)];

    private static SymbolChange Symbol(int number, string name, int added = 0, int removed = 0, bool definitionChanged = false)
        => new(number, name, added, removed, definitionChanged, InOlder: true, InNewer: true);
}

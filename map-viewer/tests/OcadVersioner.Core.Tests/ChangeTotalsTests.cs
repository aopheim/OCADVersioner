using NUnit.Framework;
using OcadVersioner.Core;
using OcadVersioner.Ocd;
using static OcadVersioner.Core.Tests.SymbolChangesTests;

namespace OcadVersioner.Core.Tests;

/// <summary>
/// The version list's numbers for a release: the symbol filter's +N and −N,
/// added up over every symbol, so the two can never disagree.
/// </summary>
[TestFixture]
public class ChangeTotalsTests
{
    private MapStore store;

    [SetUp]
    public void LoadFixtures()
    {
        store = new MapStore(capacity: 10);
        Load("base");
        Load("kari");
    }

    [TearDown]
    public void DisposeStore() => store.Dispose();

    private void Load(string name, string key = null) =>
        store.Load(key ?? name, name + ".ocd", Fixture(name + ".ocd"));

    [Test]
    public void TotalsAreTheFilterBadgesAddedUp()
    {
        SymbolChange[] symbols = [
            new(101000, "Contour", Added: 12, Removed: 3, DefinitionChanged: false, InOlder: true, InNewer: true),
            new(405000, "Forest", Added: 0, Removed: 0, DefinitionChanged: true, InOlder: true, InNewer: true),
            new(506000, "Footpath", Added: 4, Removed: 0, DefinitionChanged: false, InOlder: true, InNewer: true),
        ];

        Assert.That(SymbolChanges.Totals(symbols), Is.EqualTo(new ChangeTotals(Added: 16, Removed: 3)));
    }

    [Test]
    public void NoSymbolsIsNoChange()
        => Assert.That(SymbolChanges.Totals([]), Is.EqualTo(new ChangeTotals(0, 0)));

    [Test]
    public void APairInTheStoreTotalsWhatItsSymbolListSays()
    {
        ChangeTotals expected = SymbolChanges.Totals(store.SymbolChanges("base", "kari"));

        Assert.Multiple(() => {
            Assert.That(store.ChangeTotals("base", "kari"), Is.EqualTo(expected));
            Assert.That(expected.Added + expected.Removed, Is.GreaterThan(0), "the fixtures differ");
        });
    }

    [Test]
    public void WithNothingBeforeItEveryObjectIsAdded()
    {
        int objects = OcadFile.Read(Fixture("kari.ocd")).Objects.Count;

        Assert.That(store.ChangeTotals(null, "kari"), Is.EqualTo(new ChangeTotals(Added: objects, Removed: 0)));
    }

    [Test]
    public void AMapThatIsNotHeldHasNoTotals()
    {
        Assert.Multiple(() => {
            Assert.That(store.ChangeTotals("base", "missing"), Is.Null);
            Assert.That(store.ChangeTotals("missing", "kari"), Is.Null);
            Assert.That(store.ChangeTotals(null, "missing"), Is.Null);
        });
    }
}

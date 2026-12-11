using NUnit.Framework;
using OcadVersioner.Core;
using static OcadVersioner.Core.Tests.SymbolChangesTests;

namespace OcadVersioner.Core.Tests;

/// <summary>
/// Working out what changed per symbol costs over a second on a real map, and the
/// symbol menu asks for it every time it opens. So the store keeps the answer for
/// each pair of maps it holds, and lets it go when either map does.
/// </summary>
[TestFixture]
public class SymbolChangesCacheTests
{
    private MapStore store;

    [SetUp]
    public void LoadFixtures()
    {
        store = new MapStore(capacity: 10);
        Load("base");
        Load("kari");
        Load("ola");
    }

    [TearDown]
    public void DisposeStore() => store.Dispose();

    private void Load(string name, string key = null) =>
        store.Load(key ?? name, name + ".ocd", Fixture(name + ".ocd"));

    [Test]
    public void AskingAgainForTheSamePairGivesTheListAlreadyWorkedOut()
    {
        IReadOnlyList<SymbolChange> first = store.SymbolChanges("base", "kari");

        Assert.That(store.SymbolChanges("base", "kari"), Is.SameAs(first));
    }

    [Test]
    public void EachPairKeepsItsOwnList()
    {
        IReadOnlyList<SymbolChange> kari = store.SymbolChanges("base", "kari");
        IReadOnlyList<SymbolChange> ola = store.SymbolChanges("base", "ola");
        IReadOnlyList<SymbolChange> backwards = store.SymbolChanges("kari", "base");

        Assert.Multiple(() => {
            Assert.That(ola, Is.Not.SameAs(kari));
            Assert.That(backwards, Is.Not.SameAs(kari));
            Assert.That(store.SymbolChanges("base", "kari"), Is.SameAs(kari));
            Assert.That(store.SymbolChanges("base", "ola"), Is.SameAs(ola));
            Assert.That(store.SymbolListsHeld, Is.EqualTo(3));
        });
    }

    [Test]
    public void ReadingTheNewerMapAgainWorksTheListOutAfresh()
    {
        IReadOnlyList<SymbolChange> before = store.SymbolChanges("base", "work");
        Assert.That(before, Is.Null, "nothing is held under 'work' yet");

        Load("kari", "work");
        IReadOnlyList<SymbolChange> kari = store.SymbolChanges("base", "work");

        // The working file saved again in OCAD, under the same name.
        Load("ola", "work");
        IReadOnlyList<SymbolChange> ola = store.SymbolChanges("base", "work");

        Assert.Multiple(() => {
            Assert.That(ola, Is.Not.SameAs(kari));
            Assert.That(ola, Is.EqualTo(store.SymbolChanges("base", "ola")));
        });
    }

    [Test]
    public void ReadingTheOlderMapAgainWorksTheListOutAfresh()
    {
        IReadOnlyList<SymbolChange> first = store.SymbolChanges("base", "kari");

        Load("base");

        Assert.That(store.SymbolChanges("base", "kari"), Is.Not.SameAs(first));
    }

    [Test]
    public void ListsGoWithEitherOfTheirMaps()
    {
        store.SymbolChanges("base", "kari");
        store.SymbolChanges("kari", "ola");
        store.SymbolChanges("base", "ola");

        store.Unload("kari");

        Assert.That(store.SymbolListsHeld, Is.EqualTo(1), "only base → ola is left");
    }

    [Test]
    public void ReplacingAMapLetsGoOfItsOldLists()
    {
        store.SymbolChanges("base", "kari");

        Load("kari");

        Assert.That(store.SymbolListsHeld, Is.Zero);
    }

    [Test]
    public void AMapPushedOutOfTheStoreTakesItsListsWithIt()
    {
        using var small = new MapStore(capacity: 2);
        small.Load("base", "base.ocd", Fixture("base.ocd"));
        small.Load("kari", "kari.ocd", Fixture("kari.ocd"));
        small.SymbolChanges("base", "kari");

        small.Load("ola", "ola.ocd", Fixture("ola.ocd"));

        Assert.That(small.SymbolListsHeld, Is.Zero);
    }

    [Test]
    public void ClearingTheStoreLetsGoOfEveryList()
    {
        store.SymbolChanges("base", "kari");
        store.SymbolChanges("base", "ola");

        store.Clear();

        Assert.That(store.SymbolListsHeld, Is.Zero);
    }

    [Test]
    public void TheStoreSaysWhetherAListIsReadyWithoutWorkingItOut()
    {
        Assert.That(store.HasSymbolChanges("base", "kari"), Is.False);
        Assert.That(store.SymbolListsHeld, Is.Zero, "asking does not work it out");

        store.SymbolChanges("base", "kari");

        Assert.Multiple(() => {
            Assert.That(store.HasSymbolChanges("base", "kari"), Is.True);
            Assert.That(store.HasSymbolChanges("kari", "base"), Is.False);
            Assert.That(store.HasSymbolChanges("base", "nobody"), Is.False);
        });
    }

    [Test]
    public void AListIsNotReadyOnceItsMapIsReadAgain()
    {
        store.SymbolChanges("base", "kari");

        Load("kari");

        Assert.That(store.HasSymbolChanges("base", "kari"), Is.False);
    }

    [Test]
    public void APairThatIsNotHeldIsNotKept()
    {
        store.SymbolChanges("base", "nobody");

        Assert.That(store.SymbolListsHeld, Is.Zero);
    }
}

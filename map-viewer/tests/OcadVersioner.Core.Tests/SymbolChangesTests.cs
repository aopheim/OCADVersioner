using NUnit.Framework;

using OcadVersioner.Core;

namespace OcadVersioner.Core.Tests;

/// <summary>
/// Which symbols' objects changed between two versions, as the symbol filter's
/// badges show it. Run on the merge fixtures, whose README lists every edit Kari
/// and Ola made to base.ocd.
/// </summary>
[TestFixture]
public sealed class SymbolChangesTests
{
    private static MapStore store;

    [OneTimeSetUp]
    public void LoadFixtures()
    {
        store = new MapStore(capacity: 10);
        foreach (string name in new[] { "base", "kari", "ola", "ola_symbols", "ola_symbols_kept" })
            store.Load(name, name + ".ocd", Fixture(name + ".ocd"));
    }

    [OneTimeTearDown]
    public void DisposeStore() => store.Dispose();

    [Test]
    public void AVersionComparedWithItselfHasNoChanges()
        => Assert.That(Changed("base", "base"), Is.Empty);

    [Test]
    public void EverySymbolOfEitherVersionIsListedInNumberOrder()
    {
        IReadOnlyList<SymbolChange> changes = store.SymbolChanges("base", "kari");
        int[] numbers = [.. changes.Select(c => c.Number)];

        Assert.Multiple(() => {
            Assert.That(numbers, Is.Ordered);
            Assert.That(numbers, Is.Unique);
            // Untouched symbols are listed too, so the picker can offer them.
            Assert.That(numbers, Does.Contain(401000).And.Contain(507000));
        });
    }

    [Test]
    public void SymbolsCarryTheirNames()
    {
        SymbolChange contour = store.SymbolChanges("base", "kari").Single(c => c.Number == 101000);

        Assert.That(contour.Name, Is.Not.Empty);
    }

    [Test]
    public void KarisEditsAreCountedPerSymbol()
        => Assert.That(Changed("base", "kari"), Is.EquivalentTo(new[] {
            "101000 +1 -0",       // a new contour inside the hill
            "109000 +0 -0 def",   // the knoll's description, no knoll touched
            "204000 +0 -1",       // the east boulder deleted
            "301000 +1 -1",       // the lake reshaped: the old shape out, the new one in
            "406000 +1 -1",       // the forest reshaped
            "508000 +1 -0",       // a new narrow ride
        }));

    [Test]
    public void OlasEditsAreCountedPerSymbol()
        => Assert.That(Changed("base", "ola"), Is.EquivalentTo(new[] {
            "109000 +2 -0 def",   // two new knolls, and the description
            "204000 +1 -2",       // the middle boulder deleted, the east one moved
            "401000 +1 -1",       // the open land reshaped
            "406000 +1 -1",       // the forest reshaped
        }));

    [Test]
    public void FieldsOcadRewritesByItselfAreNotChanges()
    {
        // Ola's footpath differs from base only in its modification date and colour field.
        SymbolChange footpath = store.SymbolChanges("base", "ola").Single(c => c.Number == 507000);

        Assert.That(footpath.HasChanges, Is.False);
    }

    [Test]
    public void TheDirectionIsOlderToNewer()
        => Assert.That(Changed("kari", "base"), Does.Contain("101000 +0 -1").And.Contain("204000 +1 -0"));

    [Test]
    public void ADeletedSymbolWhoseObjectsWentWithItLosesThem()
    {
        // Ola deleted symbol 204 and its two boulders.
        SymbolChange boulder = store.SymbolChanges("base", "ola_symbols").Single(c => c.Number == 204000);

        Assert.Multiple(() => {
            Assert.That(boulder.Removed, Is.EqualTo(2));
            Assert.That(boulder.InOlder, Is.True);
            Assert.That(boulder.InNewer, Is.False);
            Assert.That(boulder.DefinitionChanged, Is.True);
        });
    }

    [Test]
    public void ADeletedSymbolWhoseObjectsStayedKeepsThem()
    {
        // Ola deleted symbol 204 but kept the boulders, now pointing at nothing.
        SymbolChange boulder = store.SymbolChanges("base", "ola_symbols_kept").Single(c => c.Number == 204000);

        Assert.Multiple(() => {
            Assert.That(boulder.Added + boulder.Removed, Is.Zero);
            Assert.That(boulder.InNewer, Is.False);
            Assert.That(boulder.DefinitionChanged, Is.True);
        });
    }

    [Test]
    public void NothingIsReportedForAVersionThatIsNotLoaded()
        => Assert.That(store.SymbolChanges("base", "nowhere"), Is.Null);

    /// <summary>The symbols with changes, as "number +added -removed [def]".</summary>
    private static string[] Changed(string older, string newer)
        => [.. store.SymbolChanges(older, newer)
                    .Where(c => c.HasChanges)
                    .Select(c => $"{c.Number} +{c.Added} -{c.Removed}" + (c.DefinitionChanged ? " def" : ""))];

    internal static byte[] Fixture(string name)
        => File.ReadAllBytes(Path.Combine(TestContext.CurrentContext.TestDirectory, "merge", name));
}

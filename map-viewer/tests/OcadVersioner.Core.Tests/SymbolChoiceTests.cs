using NUnit.Framework;

using OcadVersioner.Core;

namespace OcadVersioner.Core.Tests;

/// <summary>
/// When a choice in the symbol menu rebuilds the change overlay. The menu is
/// clicked several times in a row, the overlay takes a second to build, and the
/// page does one thing at a time - so which choice gets built, and whether it
/// needs building at all, is worth stating once and testing.
/// </summary>
[TestFixture]
public sealed class SymbolChoiceTests
{
    private const int RoughOpen = 403000;
    private const int OutOfBounds = 708000;

    private const bool Available = true, NothingToCompare = false;
    private const bool OverlayOn = true, OverlayOff = false;

    private static HashSet<int> Symbols(params int[] numbers) => [.. numbers];

    [Test]
    public void AtFirstNothingIsChosenAndNothingIsShown()
    {
        var choice = new SymbolChoice();

        Assert.Multiple(() => {
            Assert.That(choice.Selected, Is.Empty);
            Assert.That(choice.Shown, Is.Null);
            Assert.That(choice.ShowsSelection, Is.False);
        });
    }

    [Test]
    public void ChoosingSymbolsWithTheOverlayOffTurnsItOn()
    {
        var choice = new SymbolChoice();

        int ticket = choice.Choose(Symbols(RoughOpen));

        Assert.That(choice.ShouldShow(ticket, Available, OverlayOff), Is.True);
    }

    [Test]
    public void ClearingTheChoiceWithTheOverlayOffLeavesItOff()
    {
        var choice = new SymbolChoice();
        choice.Choose(Symbols(RoughOpen));

        int ticket = choice.Choose(Symbols());

        Assert.That(choice.ShouldShow(ticket, Available, OverlayOff), Is.False);
    }

    [Test]
    public void ClearingTheChoiceWithTheOverlayOnShowsTheWholeMapAgain()
    {
        var choice = new SymbolChoice();
        choice.Built(choice.Building(), OverlayOn);
        choice.Built(Built(choice, RoughOpen), OverlayOn);

        int ticket = choice.Choose(Symbols());

        Assert.That(choice.ShouldShow(ticket, Available, OverlayOn), Is.True);
    }

    [Test]
    public void OnlyTheLastOfSeveralQuickChoicesIsBuilt()
    {
        var choice = new SymbolChoice();

        int first = choice.Choose(Symbols(RoughOpen));
        int second = choice.Choose(Symbols(RoughOpen, OutOfBounds));

        Assert.Multiple(() => {
            Assert.That(choice.ShouldShow(first, Available, OverlayOff), Is.False);
            Assert.That(choice.ShouldShow(second, Available, OverlayOff), Is.True);
        });
    }

    [Test]
    public void NothingIsBuiltWhenThereIsNothingToCompare()
    {
        var choice = new SymbolChoice();

        int ticket = choice.Choose(Symbols(RoughOpen));

        Assert.That(choice.ShouldShow(ticket, NothingToCompare, OverlayOn), Is.False);
    }

    [Test]
    public void AChoiceAlreadyOnScreenIsNotBuiltAgain()
    {
        var choice = new SymbolChoice();
        choice.Choose(Symbols(OutOfBounds, RoughOpen));
        choice.Built(choice.Building(), OverlayOn);

        // Unticked and ticked again before the pause was over.
        int ticket = choice.Choose(Symbols(RoughOpen, OutOfBounds));

        Assert.Multiple(() => {
            Assert.That(choice.ShowsSelection, Is.True, "the same symbols, in another order");
            Assert.That(choice.ShouldShow(ticket, Available, OverlayOn), Is.False);
        });
    }

    [Test]
    public void TheSameChoiceIsBuiltAgainIfTheOverlayWasTurnedOff()
    {
        var choice = new SymbolChoice();
        choice.Built(Built(choice, RoughOpen), OverlayOn);
        choice.Built(choice.Building(), OverlayOff);

        int ticket = choice.Choose(Symbols(RoughOpen));

        Assert.That(choice.ShouldShow(ticket, Available, OverlayOff), Is.True);
    }

    [Test]
    public void WhileBuildingNothingCountsAsShown()
    {
        var choice = new SymbolChoice();
        choice.Built(Built(choice, RoughOpen), OverlayOn);

        IReadOnlySet<int> building = choice.Building();

        Assert.Multiple(() => {
            Assert.That(building, Is.EquivalentTo(new[] { RoughOpen }));
            Assert.That(choice.Shown, Is.Null);
        });
    }

    [Test]
    public void AChoiceMadeDuringABuildIsStillToBeBuiltAfterIt()
    {
        // The overlay is built for what was chosen when building started; a
        // click while it builds is a new choice, and the button counting it must
        // not be left over an overlay that shows the old one.
        var choice = new SymbolChoice();
        choice.Choose(Symbols(RoughOpen));
        IReadOnlySet<int> building = choice.Building();

        int during = choice.Choose(Symbols(RoughOpen, OutOfBounds));
        choice.Built(building, OverlayOn);

        Assert.Multiple(() => {
            Assert.That(choice.Shown, Is.EquivalentTo(new[] { RoughOpen }));
            Assert.That(choice.ShowsSelection, Is.False);
            Assert.That(choice.ShouldShow(during, Available, OverlayOn), Is.True);
        });
    }

    [Test]
    public void AnOverlayBuiltOffShowsNothing()
    {
        var choice = new SymbolChoice();
        choice.Choose(Symbols(RoughOpen));

        choice.Built(choice.Building(), OverlayOff);

        Assert.That(choice.Shown, Is.Null);
    }

    [Test]
    public void AFailedBuildShowsNothingButKeepsTheChoice()
    {
        var choice = new SymbolChoice();
        int ticket = choice.Choose(Symbols(RoughOpen));
        choice.Built(choice.Building(), OverlayOn);

        choice.Failed();

        Assert.Multiple(() => {
            Assert.That(choice.Shown, Is.Null);
            Assert.That(choice.Selected, Is.EquivalentTo(new[] { RoughOpen }));
            Assert.That(choice.ShouldShow(ticket, Available, OverlayOff), Is.True);
        });
    }

    [Test]
    public void StartingOverDropsAWaitingChoiceButKeepsTheSymbols()
    {
        // A different project: the choice is kept, as it is across versions,
        // but a rebuild still waiting for the clicking to pause is for maps
        // that are gone.
        var choice = new SymbolChoice();
        int ticket = choice.Choose(Symbols(RoughOpen));

        choice.Reset();

        Assert.Multiple(() => {
            Assert.That(choice.ShouldShow(ticket, Available, OverlayOff), Is.False);
            Assert.That(choice.Shown, Is.Null);
            Assert.That(choice.Selected, Is.EquivalentTo(new[] { RoughOpen }));
        });
    }

    [Test]
    public void TheChoiceIsCopied()
    {
        var choice = new SymbolChoice();
        HashSet<int> mine = Symbols(RoughOpen);

        choice.Choose(mine);
        mine.Add(OutOfBounds);

        Assert.That(choice.Selected, Is.EquivalentTo(new[] { RoughOpen }));
    }

    [Test]
    public void NoChoiceIsAnEmptyChoice()
    {
        var choice = new SymbolChoice();
        choice.Choose(Symbols(RoughOpen));

        choice.Choose(null);

        Assert.That(choice.Selected, Is.Empty);
    }

    [Test]
    public void ThePauseIsHalfASecond()
        => Assert.That(SymbolChoice.Pause, Is.EqualTo(TimeSpan.FromMilliseconds(500)));

    /// <summary>Chooses <paramref name="numbers"/> and starts building them.</summary>
    private static IReadOnlySet<int> Built(SymbolChoice choice, params int[] numbers)
    {
        choice.Choose(Symbols(numbers));
        return choice.Building();
    }
}

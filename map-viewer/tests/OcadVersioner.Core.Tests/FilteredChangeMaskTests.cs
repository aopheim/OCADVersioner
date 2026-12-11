using System.Drawing;

using NUnit.Framework;

using OcadVersioner.Core;
using OcadVersioner.Ocd;

namespace OcadVersioner.Core.Tests;

/// <summary>
/// The change overlay narrowed to chosen symbols - "have any contours been
/// edited?" - rendered from the merge fixtures, where Kari reshaped the lake (301)
/// and the forest (406), drew a ride (508) and a contour (101) and deleted a
/// boulder (204), and left the open land (401) and the footpath (507) alone.
/// </summary>
[TestFixture]
public sealed class FilteredChangeMaskTests
{
    private const int Lake = 301000;
    private const int OpenLand = 401000;
    private const int Footpath = 507000;

    private static MapStore store;
    private static ChangeMaskPlan plan;
    private static byte[] wholeMap;

    [OneTimeSetUp]
    public void LoadFixtures()
    {
        store = new MapStore(capacity: 4);
        store.Load("base", "base.ocd", SymbolChangesTests.Fixture("base.ocd"));
        store.Load("kari", "kari.ocd", SymbolChangesTests.Fixture("kari.ocd"));
        plan = store.PlanChangeMask("base", "kari");
        wholeMap = store.RenderChangeMask("base", "kari", plan);
    }

    [OneTimeTearDown]
    public void DisposeStore() => store.Dispose();

    [Test]
    public void TheFixtureHasChangesToFind()
        => Assert.That(ChangedPixels(wholeMap), Is.GreaterThan(0));

    [Test]
    public void NoSymbolsChosenIsTheWholeMap()
        => Assert.Multiple(() => {
            Assert.That(store.RenderChangeMask("base", "kari", plan, symbols: []), Is.EqualTo(wholeMap));
            Assert.That(store.RenderChangeMask("base", "kari", plan, symbols: null), Is.EqualTo(wholeMap));
        });

    [Test]
    public void SymbolsNobodyTouchedShowNoChanges()
        => Assert.That(ChangedPixels(store.RenderChangeMask("base", "kari", plan, [OpenLand, Footpath])), Is.Zero);

    [Test]
    public void AnEditedSymbolShowsItsChangesAndNoOthers()
    {
        byte[] lake = store.RenderChangeMask("base", "kari", plan, [Lake]);

        Assert.Multiple(() => {
            Assert.That(ChangedPixels(lake), Is.GreaterThan(0));
            Assert.That(ChangedPixels(lake), Is.LessThan(ChangedPixels(wholeMap)));
            Assert.That(ChangedPixelsOutside(lake, LakeExtentInPixels()), Is.Zero,
                        "Every changed pixel should be where the lake was or is.");
        });
    }

    [Test]
    public void ChoosingSymbolsLeavesTheMapsDrawingAsBefore()
    {
        // The tiles are drawn from these very maps, so choosing symbols must not
        // leave any of them hidden (ChosenSymbolsRenderTests: it never hides any).
        RectangleF area = plan.Area;
        byte[] before = store.Render("kari", area, 128).Rgba;

        store.RenderChangeMask("base", "kari", plan, [Lake]);

        Assert.That(store.Render("kari", area, 128).Rgba, Is.EqualTo(before));
    }

    private static int ChangedPixels(byte[] mask) => mask.Count(b => (b & ChangeMask.ChangeBits) != 0);

    private static int ChangedPixelsOutside(byte[] mask, Rectangle allowed)
    {
        int outside = 0;
        for (int i = 0; i < mask.Length; i++) {
            if ((mask[i] & ChangeMask.ChangeBits) != 0 && !allowed.Contains(i % plan.Width, i / plan.Width))
                outside++;
        }
        return outside;
    }

    /// <summary>
    /// Where the lake is in either version, in mask pixels, with a little room for
    /// the comparison's tolerance. OCAD records extents in hundredths of a
    /// millimetre, y up; the mask's rows run down from the top of the paper.
    /// </summary>
    private static Rectangle LakeExtentInPixels()
    {
        Bounds[] extents = [.. new[] { "base.ocd", "kari.ocd" }
            .SelectMany(name => OcadFile.Read(SymbolChangesTests.Fixture(name)).Objects)
            .Where(o => o.Symbol == Lake)
            .Select(o => o.Bounds)];

        double pixelsPerMm = plan.Width / (double)plan.Area.Width;
        const int Room = 4;
        int left = (int)Math.Floor((extents.Min(b => b.MinX) / 100.0 - plan.Area.Left) * pixelsPerMm) - Room;
        int right = (int)Math.Ceiling((extents.Max(b => b.MaxX) / 100.0 - plan.Area.Left) * pixelsPerMm) + Room;
        int top = (int)Math.Floor((plan.Area.Bottom - extents.Max(b => b.MaxY) / 100.0) * pixelsPerMm) - Room;
        int bottom = (int)Math.Ceiling((plan.Area.Bottom - extents.Min(b => b.MinY) / 100.0) * pixelsPerMm) + Room;
        return Rectangle.FromLTRB(left, top, right, bottom);
    }
}

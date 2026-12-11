using System.Drawing;

using NUnit.Framework;

using OcadVersioner.Core;

using PurplePen.MapModel;

using SkiaSharp;

namespace OcadVersioner.Core.Tests;

/// <summary>
/// Drawing only some symbols, for the symbol-filtered change mask, without
/// touching the map: the map is the one the tiles are drawn from, and hiding
/// symbols on it is only safe for as long as nothing else draws at the same time.
/// </summary>
/// <remarks>
/// The renderer is vendored unmodified, so it has no "only these symbols" option;
/// Core walks the symbols itself. PurplePen's own drawing is the yardstick: with
/// every symbol the walk must match it pixel for pixel, and with some it must
/// match PurplePen drawing the map with the rest hidden.
/// </remarks>
[TestFixture]
public sealed class ChosenSymbolsRenderTests
{
    private const int Contour = 101000;
    private const int Lake = 301000;
    private const int Forest = 406000;
    private const int OpenLand = 401000;
    private const int Footpath = 507000;

    private static MapStore store;
    private static ChangeMaskPlan plan;

    private static readonly MapRenderSettings Crisp = new() { AntiAlias = false };
    private static readonly MapRenderSettings Smooth = new();

    [OneTimeSetUp]
    public void LoadFixtures()
    {
        store = new MapStore(capacity: 4);
        store.Load("base", "base.ocd", SymbolChangesTests.Fixture("base.ocd"));
        store.Load("kari", "kari.ocd", SymbolChangesTests.Fixture("kari.ocd"));
        plan = store.PlanChangeMask("base", "kari");
    }

    [OneTimeTearDown]
    public void DisposeStore() => store.Dispose();

    private static Map MapOf(string key) => store.Get(key).Map;

    private static byte[] Pixels(MapRenderResult result)
    {
        using SKBitmap bitmap = result.Bitmap;
        return bitmap.Bytes;
    }

    private static byte[] Draw(Map map, MapRenderSettings settings, Func<SymDef, bool> symbolsOnly = null)
        => Pixels(MapRenderer.Render(map, plan.Area, plan.Width, plan.Height, settings, symbolsOnly: symbolsOnly));

    /// <summary>PurplePen drawing the map with every other symbol hidden: the old way, kept as the yardstick.</summary>
    private static byte[] DrawWithOthersHidden(Map map, MapRenderSettings settings, int[] numbers)
    {
        List<SymDef> hidden = [];
        try {
            using (map.Write()) {
                foreach (SymDef symdef in map.AllSymdefs) {
                    if (map.IsSymdefVisible(symdef) && !numbers.Contains(MapStore.SymbolNumber(symdef))) {
                        map.SetSymdefVisible(symdef, false);
                        hidden.Add(symdef);
                    }
                }
            }
            return Draw(map, settings);
        }
        finally {
            using (map.Write()) {
                foreach (SymDef symdef in hidden)
                    map.SetSymdefVisible(symdef, true);
            }
        }
    }

    [TestCase("base")]
    [TestCase("kari")]
    public void DrawingEverySymbolOneByOneIsPurplePensOwnDrawing(string key)
        => Assert.Multiple(() => {
            Assert.That(Draw(MapOf(key), Crisp, _ => true), Is.EqualTo(Draw(MapOf(key), Crisp)), "crisp");
            Assert.That(Draw(MapOf(key), Smooth, _ => true), Is.EqualTo(Draw(MapOf(key), Smooth)), "anti-aliased");
        });

    [TestCase(new[] { Lake })]
    [TestCase(new[] { Contour, Forest })]
    [TestCase(new[] { OpenLand, Footpath })]
    [TestCase(new[] { Lake, Contour, Forest, OpenLand, Footpath })]
    public void ChosenSymbolsDrawAsPurplePenDrawsThemWithTheRestHidden(int[] numbers)
    {
        Map kari = MapOf("kari");

        Assert.That(Draw(kari, Crisp, s => numbers.Contains(MapStore.SymbolNumber(s))),
                    Is.EqualTo(DrawWithOthersHidden(kari, Crisp, numbers)));
    }

    [Test]
    public void NoSymbolsChosenDrawsABlankSheet()
    {
        byte[] blank = Draw(MapOf("kari"), Crisp, _ => false);

        Assert.That(blank.Distinct(), Is.EquivalentTo(new byte[] { 255 }), "white, opaque");
    }

    [Test]
    public void AFilteredChangeMaskOnlyReadsTheMaps()
    {
        // Another thread reading the map, as a tile being drawn alongside would.
        // A mask that only reads goes ahead beside it; one that changes the map
        // needs the write lock, and so has to wait until the reader gives up.
        using var maskDone = new ManualResetEventSlim();
        using var reading = new ManualResetEventSlim();
        bool readerGaveUp = false;

        var reader = new Thread(() => {
            using (MapOf("kari").Read()) {
                reading.Set();
                readerGaveUp = !maskDone.Wait(TimeSpan.FromSeconds(5));
            }
        });
        reader.Start();
        reading.Wait();

        store.RenderChangeMask("base", "kari", plan, [Lake]);
        maskDone.Set();
        reader.Join();

        Assert.That(readerGaveUp, Is.False, "the mask waited for the map to be free to change");
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;

using PurplePen.Graphics2D;
using PurplePen.MapModel;

using Map_SkiaStd;
using SkiaSharp;

namespace OcadVersioner.Core
{
    /// <summary>Knobs that change what the renderer draws, as opposed to where.</summary>
    public sealed class MapRenderSettings
    {
        /// <summary>Draw OCAD and bitmap templates underneath the map.</summary>
        public RenderTemplateOption Templates { get; init; } = RenderTemplateOption.MapAndTemplates;

        /// <summary>
        /// Blend colours flagged as overprinting, using Darken.
        /// </summary>
        /// <remarks>
        /// Matches what OCAD and Purple Pen show. This is the setting most likely
        /// to render differently between desktop Skia and the WebAssembly build,
        /// because it pushes an offscreen layer, so it is worth diffing explicitly.
        /// </remarks>
        public bool BlendOverprintedColors { get; init; } = true;

        /// <summary>
        /// Render area patterns by building pattern brushes (<c>true</c>, the
        /// default) rather than by stamping each glyph individually (<c>false</c>).
        /// </summary>
        /// <remarks>
        /// Measured in the browser on large_map.ocd, with the cases interleaved so
        /// that JIT drift cancels: brushes draw a dense 128 mm tile in 0.60x the
        /// time stamping takes (291 ms against 485 ms), and 0.81x at fitted extent,
        /// where minResolution culls most patterns anyway. No other render option
        /// comes close; anti-aliasing, templates and overprint blending turned off
        /// together save less than this one setting does.
        ///
        /// The two paths are not pixel-identical. 9.6% of pixels differ and 3%
        /// substantially, all of it the phase of stipples in vegetation and
        /// rough-open - nothing is missing or misplaced. Set this false for the
        /// stamped rendering; OcadVersioner.RenderCli --no-pattern-bitmaps writes one
        /// to compare against.
        /// </remarks>
        public bool UsePatternBitmaps { get; init; } = true;

        public bool AntiAlias { get; init; } = true;

        /// <summary>Colour drawn behind the map. Defaults to opaque white.</summary>
        public CmykColor Background { get; init; } = CmykColor.FromCmyk(0, 0, 0, 0);
    }

    /// <summary>A rendered map image and how long it took to produce.</summary>
    public sealed record MapRenderResult(SKBitmap Bitmap, TimeSpan RenderTime);

    /// <summary>
    /// Draws a <see cref="Map"/> onto a Skia bitmap.
    /// </summary>
    /// <remarks>
    /// The whole renderer is vendored; this is only the adapter that builds a
    /// <see cref="RenderOptions"/>, creates a Skia graphics target and calls
    /// <c>Map.Draw</c>. Purple Pen's own Avalonia front end does the same job in
    /// about fifty lines (<c>AvPurplePen/CacheableMapDisplay.cs</c>).
    /// </remarks>
    public static class MapRenderer
    {
        /// <summary>
        /// Renders <paramref name="mapArea"/> of <paramref name="map"/> into a
        /// bitmap <paramref name="pixelWidth"/> by <paramref name="pixelHeight"/>.
        /// </summary>
        /// <param name="throwOnCancel">
        /// Invoked after each colour layer. Throw from it to abort a render that is
        /// no longer wanted - for instance because the user panned again.
        /// </param>
        /// <param name="symbolsOnly">
        /// Draw only the symbols of the definitions this picks, and no templates;
        /// <c>null</c> draws everything. Either way the map is only read.
        /// </param>
        public static MapRenderResult Render(
            Map map,
            RectangleF mapArea,
            int pixelWidth,
            int pixelHeight,
            MapRenderSettings settings = null,
            Action throwOnCancel = null,
            Func<SymDef, bool> symbolsOnly = null)
        {
            ArgumentNullException.ThrowIfNull(map);
            ArgumentOutOfRangeException.ThrowIfLessThan(pixelWidth, 1);
            ArgumentOutOfRangeException.ThrowIfLessThan(pixelHeight, 1);

            settings ??= new MapRenderSettings();

            RenderOptions renderOptions = new() {
                minResolution = MinResolutionFor(mapArea, pixelWidth, pixelHeight),
                usePatternBitmaps = settings.UsePatternBitmaps,
                renderTemplates = settings.Templates,
                blendOverprintedColors = settings.BlendOverprintedColors,
            };

            var stopwatch = Stopwatch.StartNew();

            // 'inverted: true' flips the Y axis: OCAD paper coordinates run upwards,
            // screen coordinates run downwards.
            var target = new Skia_BitmapGraphicsTarget(
                pixelWidth, pixelHeight,
                alpha: false,
                initialColor: settings.Background,
                rectangle: mapArea,
                inverted: true);

            SKBitmap bitmap;
            using (target) {
                target.PushAntiAliasing(settings.AntiAlias);

                using (map.Read()) {
                    if (symbolsOnly is null)
                        map.Draw(target, mapArea, renderOptions, throwOnCancel);
                    else
                        DrawSymbolsOnly(map, symbolsOnly, target, mapArea, renderOptions, throwOnCancel);
                }

                bitmap = ((Skia_Bitmap)target.FinishBitmap()).Bitmap;
            }

            stopwatch.Stop();
            return new MapRenderResult(bitmap, stopwatch.Elapsed);
        }

        /// <summary>
        /// Draws the symbols of the symbol definitions <paramref name="symbolsOnly"/> picks,
        /// as <c>Map.Draw</c> would draw them with every other definition hidden.
        /// </summary>
        /// <remarks>
        /// Hiding the rest on the map would do it in one line, but it changes the
        /// map - the very one the tiles are drawn from - and needs its write lock.
        /// The renderer is vendored unmodified, so it cannot be given a filter; this
        /// walks the map instead, under a read lock, in <c>Map.Draw</c>'s order:
        /// the image layer, each colour from the bottom, then the layout layer, and
        /// within a colour each definition in turn, its symbols sorted where the
        /// definition asks for it, with the same culling and overprint blending.
        /// ChosenSymbolsRenderTests hold the two to the same pixels. Templates are
        /// left out: they are not symbols, so nobody chose them.
        /// </remarks>
        private static void DrawSymbolsOnly(Map map, Func<SymDef, bool> symbolsOnly, IGraphicsTarget target,
                                     RectangleF area, RenderOptions options, Action throwOnCancel)
        {
            List<SymDef> chosen = [.. map.AllSymdefs.Where(s => map.IsSymdefVisible(s) && symbolsOnly(s))];

            DrawLayer(map.ImageColor);
            foreach (SymColor color in map.AllColors)
                DrawLayer(color);
            if (!map.HideLayout)
                DrawLayer(map.LayoutColor);

            void DrawLayer(SymColor color)
            {
                bool blending = false;

                foreach (SymDef symdef in chosen) {
                    if (!symdef.HasColor(color))
                        continue;

                    List<Symbol> symbols = [.. symdef.Symbols];
                    if (symdef.SortSymbolsForDrawing)
                        symbols.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));

                    foreach (Symbol symbol in symbols) {
                        if (!symbol.IsVisible || !symbol.BoundingBox.IntersectsWith(area) || !symbol.MayIntersectRect(area))
                            continue;

                        if (options.blendOverprintedColors && color.OverPrint && !blending) {
                            target.PushBlending(BlendMode.Darken);
                            blending = true;
                        }

                        symbol.Draw(target, color, options);
                    }
                }

                if (blending)
                    target.PopBlending();

                throwOnCancel?.Invoke();
            }
        }

        /// <summary>
        /// Paper millimetres per destination pixel, which is what tells the renderer
        /// how much detail to cull.
        /// </summary>
        /// <remarks>
        /// On a high-DPI display the caller must pass physical pixels, not CSS
        /// pixels; using CSS pixels makes this value twice too coarse and drops
        /// features that should be drawn.
        /// </remarks>
        public static float MinResolutionFor(RectangleF mapArea, int pixelWidth, int pixelHeight)
            => Math.Min(mapArea.Width / pixelWidth, mapArea.Height / pixelHeight);

        /// <summary>
        /// Pixel height that preserves the aspect ratio of <paramref name="mapArea"/>
        /// at a given pixel width.
        /// </summary>
        public static int HeightForWidth(RectangleF mapArea, int pixelWidth)
            => Math.Max(1, (int)Math.Ceiling(pixelWidth * mapArea.Height / mapArea.Width));
    }
}

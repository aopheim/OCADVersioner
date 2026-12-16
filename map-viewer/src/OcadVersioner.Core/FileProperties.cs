using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using OcadVersioner.Ocd;

using PurplePen.MapModel;

namespace OcadVersioner.Core
{
    /// <summary>The headings file properties are listed under.</summary>
    public enum FilePropertyGroup { MapFrame, SymbolsAndColours, Content, BackgroundsAndPrint, File }

    /// <summary>Which property of the file a row is about. Its name is what the page looks its text up by.</summary>
    public enum FilePropertyId
    {
        Scale, Rotation, CoordinateSystem, MapOrigin, GridDistance,
        Symbols, SymbolsInUse, HiddenSymbols, Colours,
        Objects, Points, Lines, Areas, Texts,
        BackgroundMaps, PrintScale, PrintArea,
        FileFormat, OcadBuild
    }

    /// <summary>What happened to a property whose value reads the same on both sides.</summary>
    public enum FilePropertyNoteKind
    {
        /// <summary>Items only the newer version has; counted.</summary>
        Added,
        /// <summary>Items only the older version has; counted.</summary>
        Removed,
        /// <summary>Background maps that were moved, rotated or resized; counted.</summary>
        Moved,
        /// <summary>Items both versions have, with other content; counted.</summary>
        Edited,
        /// <summary>The same items in another order.</summary>
        Reordered,
        /// <summary>The same size in another place.</summary>
        Shifted,
        /// <summary>A difference too small, or of a kind, for the value to show.</summary>
        Other
    }

    /// <param name="Count">How many items, or 0 where counting means nothing.</param>
    public sealed record FilePropertyNote(FilePropertyNoteKind Kind, int Count = 0);

    /// <summary>One property of the OCAD file itself, in two versions.</summary>
    /// <param name="Older">The older version's value as shown, or null if the file does not set it.</param>
    /// <param name="Newer">The newer version's value as shown, or null if the file does not set it.</param>
    /// <param name="Notes">
    /// What changed, when the two values read the same - sixteen background maps
    /// both times, two of them moved. Empty otherwise: the values speak for themselves.
    /// </param>
    public sealed record FileProperty(FilePropertyId Id, FilePropertyGroup Group, string Older, string Newer,
                                      bool Changed, IReadOnlyList<FilePropertyNote> Notes);

    /// <summary>A property in the table. <paramref name="StartsGroup"/> is true on the first row of each group.</summary>
    public sealed record FilePropertyRow(FileProperty Property, bool StartsGroup);

    /// <summary>
    /// Compares the properties of two OCAD files: scale, georeference, symbol set,
    /// colours, object counts, background maps, print settings.
    /// </summary>
    /// <remarks>
    /// Left out is what differs without anyone changing the map: view position,
    /// selection, recent files, and whether a background map is shown.
    ///
    /// Values are text, written the same in every language; a value the file does
    /// not set is null, for the page to put into words.
    /// </remarks>
    public static class FileProperties
    {
        /// <summary>The template fields that place it: position, angles and pixel size.</summary>
        private const string PlacementFields = "xyabuv";

        private static readonly ContentComparer Exact = new(toleranceUnits: 0);

        /// <summary>Every property, changed or not, in the order they are listed.</summary>
        public static IReadOnlyList<FileProperty> Between(OcadFile older, OcadFile newer)
        {
            ArgumentNullException.ThrowIfNull(older);
            ArgumentNullException.ThrowIfNull(newer);

            return [
                .. MapFrame(older, newer),
                .. SymbolsAndColours(older, newer),
                .. Content(older, newer),
                .. BackgroundsAndPrint(older, newer),
                Property(FilePropertyId.FileFormat, FilePropertyGroup.File, older, newer, f => f.Version, v => $"OCAD {v}"),
                Property(FilePropertyId.OcadBuild, FilePropertyGroup.File, older, newer, f => f.Build, b => b),
            ];
        }

        /// <summary>The rows to show: all of them, or only the changed ones.</summary>
        public static IReadOnlyList<FilePropertyRow> Rows(IReadOnlyList<FileProperty> properties, bool changedOnly)
        {
            List<FilePropertyRow> rows = [];
            foreach (FileProperty property in properties.Where(p => p.Changed || !changedOnly))
                rows.Add(new(property, rows.Count == 0 || rows[^1].Property.Group != property.Group));
            return rows;
        }

        private static IEnumerable<FileProperty> MapFrame(OcadFile older, OcadFile newer)
        {
            const FilePropertyGroup Group = FilePropertyGroup.MapFrame;

            yield return Property(FilePropertyId.Scale, Group, older, newer, f => f.Scale, ScaleText);
            yield return Property(FilePropertyId.Rotation, Group, older, newer,
                f => Setting(f, SettingType.Scale)?.NumberField('a') ?? 0, a => Number(a) + "°");
            yield return Property(FilePropertyId.CoordinateSystem, Group, older, newer, CoordinateSystemOf, s => s?.Name);
            yield return Property(FilePropertyId.MapOrigin, Group, older, newer, OriginOf,
                o => o is (double x, double y) ? $"{Number(x)}, {Number(y)}" : null);
            yield return Property(FilePropertyId.GridDistance, Group, older, newer,
                f => Setting(f, SettingType.Scale)?.NumberField('d'), d => d is double metres ? Number(metres) + " m" : null);
        }

        private static IEnumerable<FileProperty> SymbolsAndColours(OcadFile older, OcadFile newer)
        {
            const FilePropertyGroup Group = FilePropertyGroup.SymbolsAndColours;

            // Saving in another format rewrites every symbol record, which is the
            // file format's change and not two hundred edited symbols.
            bool sameFormat = older.Version == newer.Version;
            yield return Items(FilePropertyId.Symbols, Group, older.Symbols, newer.Symbols, s => s.Number,
                (a, b) => !sameFormat || Exact.Same(a, b) ? null : FilePropertyNoteKind.Edited);
            yield return Items(FilePropertyId.SymbolsInUse, Group, SymbolsInUse(older), SymbolsInUse(newer), n => n);
            yield return Items(FilePropertyId.HiddenSymbols, Group, HiddenSymbols(older), HiddenSymbols(newer), n => n);
            yield return Items(FilePropertyId.Colours, Group,
                Settings(older, SettingType.Color), Settings(newer, SettingType.Color), c => c.Field('n') ?? c.FirstField,
                (a, b) => Exact.Same(a, b) ? null : FilePropertyNoteKind.Edited,
                // Colours print in the order they are listed, so the order is part of the map.
                ordered: true);
        }

        private static IEnumerable<FileProperty> Content(OcadFile older, OcadFile newer)
        {
            FileProperty Count(FilePropertyId id, params ObjectType[] types)
                => Property(id, FilePropertyGroup.Content, older, newer,
                    f => types.Length == 0 ? f.Objects.Count : f.Objects.Count(o => types.Contains(o.Type)), n => Number(n));

            yield return Count(FilePropertyId.Objects);
            yield return Count(FilePropertyId.Points, ObjectType.Point);
            yield return Count(FilePropertyId.Lines, ObjectType.Line, ObjectType.Rectangle);
            yield return Count(FilePropertyId.Areas, ObjectType.Area);
            yield return Count(FilePropertyId.Texts, ObjectType.UnformattedText, ObjectType.FormattedText, ObjectType.LineText);
        }

        private static IEnumerable<FileProperty> BackgroundsAndPrint(OcadFile older, OcadFile newer)
        {
            const FilePropertyGroup Group = FilePropertyGroup.BackgroundsAndPrint;

            yield return Items(FilePropertyId.BackgroundMaps, Group,
                Settings(older, SettingType.Template), Settings(newer, SettingType.Template), FileNameOf,
                (a, b) => Exact.Same(a, b) ? null
                        : PlacementFields.Any(field => a.Field(field) != b.Field(field)) ? FilePropertyNoteKind.Moved
                        : FilePropertyNoteKind.Edited);
            yield return Property(FilePropertyId.PrintScale, Group, older, newer,
                f => Setting(f, SettingType.Print)?.NumberField('a') is double scale and > 0 ? scale : (double?)null,
                s => s is double scale ? ScaleText(scale) : null);
            yield return Property(FilePropertyId.PrintArea, Group, older, newer, PrintAreaOf,
                a => a is PrintArea area ? $"{Number(area.Width)} × {Number(area.Height)} mm" : null,
                FilePropertyNoteKind.Shifted);
        }

        /// <summary>A property with a single value in each file.</summary>
        /// <param name="unseen">What to call a change that does not show in the text.</param>
        private static FileProperty Property<T>(FilePropertyId id, FilePropertyGroup group, OcadFile older, OcadFile newer,
                                                Func<OcadFile, T> valueOf, Func<T, string> textOf,
                                                FilePropertyNoteKind unseen = FilePropertyNoteKind.Other)
        {
            T before = valueOf(older), after = valueOf(newer);
            return Described(id, group, textOf(before), textOf(after),
                EqualityComparer<T>.Default.Equals(before, after) ? [] : [new(unseen)]);
        }

        /// <summary>
        /// A property that is a collection, shown as how many there are and
        /// compared item by item: twelve colours can be twelve other colours.
        /// </summary>
        /// <param name="keyOf">
        /// What makes an item the same one in both files. Items sharing a key are
        /// matched in the order they come.
        /// </param>
        /// <param name="compare">What happened to an item both files have, or null for nothing.</param>
        private static FileProperty Items<T, TKey>(FilePropertyId id, FilePropertyGroup group,
                                                   IReadOnlyCollection<T> older, IReadOnlyCollection<T> newer,
                                                   Func<T, TKey> keyOf,
                                                   Func<T, T, FilePropertyNoteKind?> compare = null,
                                                   bool ordered = false)
        {
            Dictionary<(TKey, int), T> before = Keyed(older, keyOf), after = Keyed(newer, keyOf);
            List<(TKey, int)> kept = [.. before.Keys.Where(after.ContainsKey)];
            List<FilePropertyNote> notes = [];

            void Note(FilePropertyNoteKind kind, int count)
            {
                if (count > 0)
                    notes.Add(new(kind, count));
            }

            Note(FilePropertyNoteKind.Added, after.Count - kept.Count);
            Note(FilePropertyNoteKind.Removed, before.Count - kept.Count);
            if (compare is not null) {
                foreach (IGrouping<FilePropertyNoteKind, FilePropertyNoteKind> kind in kept
                             .Select(key => compare(before[key], after[key])).OfType<FilePropertyNoteKind>()
                             .GroupBy(k => k).OrderBy(g => g.Key))
                    Note(kind.Key, kind.Count());
            }
            if (ordered && !kept.SequenceEqual(after.Keys.Where(before.ContainsKey)))
                notes.Add(new(FilePropertyNoteKind.Reordered));

            return Described(id, group, Number(older.Count), Number(newer.Count), notes);
        }

        /// <summary>The finished property; what happened is only kept where the values do not show it.</summary>
        private static FileProperty Described(FilePropertyId id, FilePropertyGroup group, string older, string newer,
                                              IReadOnlyList<FilePropertyNote> happened)
            => new(id, group, older, newer, happened.Count > 0, older == newer ? happened : []);

        /// <summary>Items by key and, for a key that repeats, which occurrence; in file order.</summary>
        private static Dictionary<(TKey, int), T> Keyed<T, TKey>(IEnumerable<T> items, Func<T, TKey> keyOf)
        {
            Dictionary<(TKey, int), T> keyed = [];
            foreach (T item in items) {
                int occurrence = 0;
                while (!keyed.TryAdd((keyOf(item), occurrence), item))
                    occurrence++;
            }
            return keyed;
        }

        private static OcadSetting Setting(OcadFile file, int type) => file.Settings.FirstOrDefault(s => s.Type == type);

        private static List<OcadSetting> Settings(OcadFile file, int type) => [.. file.Settings.Where(s => s.Type == type)];

        /// <summary>The symbols some object is drawn with. Graphics and images have no symbol.</summary>
        private static List<int> SymbolsInUse(OcadFile file)
            => [.. file.Objects.Select(o => o.Symbol).Where(number => number > 0).Distinct()];

        private static List<int> HiddenSymbols(OcadFile file)
            => [.. file.Symbols.Where(s => s.IsHidden).Select(s => s.Number)];

        /// <summary>A background map's file, without the folder, which differs between computers.</summary>
        private static string FileNameOf(OcadSetting template)
            => template.FirstField[(template.FirstField.LastIndexOfAny(['\\', '/']) + 1)..];

        /// <param name="GridAndZone">OCAD's number for the grid, which tells datums apart that share a name.</param>
        private sealed record CoordinateSystem(string Name, int GridAndZone);

        /// <summary>The map's coordinate system, or null when it is not in real-world coordinates.</summary>
        private static CoordinateSystem CoordinateSystemOf(OcadFile file)
        {
            if (Setting(file, SettingType.Scale) is not { } setting || setting.NumberField('r') is null or 0)
                return null;

            int grid = (int)(setting.NumberField('i') ?? 0);
            int epsg = (int)(setting.NumberField('e') ?? 0);
            string name = UtmZone(grid);

            return new((name, epsg) switch {
                (null, 0) => $"OCAD {grid}",
                (null, _) => $"EPSG:{epsg}",
                (_, 0) => name,
                _ => $"{name} (EPSG:{epsg})"
            }, grid);
        }

        /// <summary>"UTM 32N" for one of OCAD's UTM grids, otherwise null.</summary>
        private static string UtmZone(int gridAndZone)
        {
            string[] proj4 = new RealWorldCoords { RealWorldGridAndZone = gridAndZone }.Proj4String?.Split(' ') ?? [];
            string zone = proj4.FirstOrDefault(part => part.StartsWith("+zone=", StringComparison.Ordinal))?["+zone=".Length..];

            return proj4.Contains("+proj=utm") && zone is not null
                ? $"UTM {zone}{(proj4.Contains("+south") ? "S" : "N")}"
                : null;
        }

        /// <summary>Where the paper's origin is in real-world metres, or null when the map has no such place.</summary>
        private static (double X, double Y)? OriginOf(OcadFile file)
            => CoordinateSystemOf(file) is not null
               && Setting(file, SettingType.Scale) is { } setting
               && setting.NumberField('x') is double x && setting.NumberField('y') is double y
                ? (x, y)
                : null;

        /// <summary>The printed part of the map, in millimetres of paper.</summary>
        private sealed record PrintArea(double Left, double Bottom, double Right, double Top)
        {
            public double Width => Math.Abs(Right - Left);
            public double Height => Math.Abs(Top - Bottom);
        }

        private static PrintArea PrintAreaOf(OcadFile file)
            => Setting(file, SettingType.Print) is { } print
               && print.NumberField('L') is double left && print.NumberField('B') is double bottom
               && print.NumberField('R') is double right && print.NumberField('T') is double top
               && left != right && bottom != top
                ? new(left, bottom, right, top)
                : null;

        private static string ScaleText(double scale) => "1:" + Number(scale);

        /// <summary>At most two decimals, with thousands set apart by a space that does not break.</summary>
        private static string Number(double value) => value.ToString("#,0.##", Format);

        private static readonly NumberFormatInfo Format = new() { NumberGroupSeparator = " " };
    }
}

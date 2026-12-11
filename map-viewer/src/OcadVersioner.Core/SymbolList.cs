using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace OcadVersioner.Core
{
    /// <summary>One button of the symbol filter: a hundred of symbol numbers.</summary>
    /// <param name="Number">1 for 1xx, 2 for 2xx..., or <see cref="SymbolList.Other"/>.</param>
    /// <param name="Symbols">How many symbols it holds.</param>
    /// <param name="Changed">How many of them changed.</param>
    public sealed record SymbolCategory(int Number, int Symbols, int Changed);

    /// <summary>
    /// What the symbol filter lists and what its controls do, so the page only
    /// draws the answers.
    /// </summary>
    /// <remarks>
    /// Categories follow the hundreds of the symbol number, which is how the IOF
    /// standards (ISOM, ISSprOM) group their symbols: 1xx landforms, 2xx rock,
    /// 3xx water, 4xx vegetation, 5xx man-made, 6xx technical, 7xx course
    /// planning. A map on another standard still gets sensible buttons - its own
    /// hundreds - with no setup.
    /// </remarks>
    public static class SymbolList
    {
        /// <summary>The category of numbers outside 100.000-999.999.</summary>
        public const int Other = 0;

        /// <summary>A symbol number as OCAD writes it, e.g. 204002 as "204.002".</summary>
        public static string Display(int number)
            => (number / 1000).ToString(CultureInfo.InvariantCulture) + "."
             + (number % 1000).ToString("000", CultureInfo.InvariantCulture);

        /// <summary>The hundred a symbol number is in: 1 for 101.000, 5 for 521.000.</summary>
        public static int Category(int number)
        {
            int whole = number / 1000;
            return whole is >= 100 and <= 999 ? whole / 100 : Other;
        }

        /// <summary>
        /// The symbols to list, in the order given: those matching
        /// <paramref name="query"/> by number or name, and, with
        /// <paramref name="changedOnly"/>, only those that changed - or are chosen,
        /// since hiding a chosen symbol would hide part of what the overlay shows.
        /// </summary>
        public static IReadOnlyList<SymbolChange> Visible(IEnumerable<SymbolChange> symbols, string query,
                                                          bool changedOnly, IReadOnlyCollection<int> selected)
        {
            ArgumentNullException.ThrowIfNull(symbols);
            string wanted = query?.Trim() ?? "";

            return [.. symbols.Where(s =>
                (!changedOnly || s.HasChanges || (selected?.Contains(s.Number) ?? false))
                && (wanted.Length == 0
                    || Display(s.Number).Contains(wanted, StringComparison.OrdinalIgnoreCase)
                    || (s.Name ?? "").Contains(wanted, StringComparison.OrdinalIgnoreCase)))];
        }

        /// <summary>The categories the symbols fall in, numbered ones in order and <see cref="Other"/> last.</summary>
        public static IReadOnlyList<SymbolCategory> Categories(IEnumerable<SymbolChange> symbols)
        {
            ArgumentNullException.ThrowIfNull(symbols);

            return [.. symbols
                .GroupBy(s => Category(s.Number))
                .OrderBy(g => g.Key == Other ? int.MaxValue : g.Key)
                .Select(g => new SymbolCategory(g.Key, g.Count(), g.Count(s => s.HasChanges)))];
        }

        /// <summary>
        /// Whether every symbol in <paramref name="category"/> is chosen (<c>true</c>),
        /// none is (<c>false</c>), or some are (<c>null</c>).
        /// </summary>
        public static bool? IsChosen(IEnumerable<SymbolChange> symbols, IReadOnlyCollection<int> selected, int category)
        {
            int[] inCategory = NumbersIn(symbols, category);
            int chosen = inCategory.Count(selected.Contains);
            return chosen == 0 ? false : chosen == inCategory.Length ? true : null;
        }

        /// <summary>
        /// The selection after pressing a category's button: every symbol in it
        /// chosen, or, if they all were already, none of them.
        /// </summary>
        public static IReadOnlySet<int> ToggleCategory(IEnumerable<SymbolChange> symbols,
                                                       IReadOnlyCollection<int> selected, int category)
        {
            HashSet<int> result = [.. selected];
            int[] inCategory = NumbersIn(symbols, category);

            if (inCategory.All(result.Contains))
                result.ExceptWith(inCategory);
            else
                result.UnionWith(inCategory);

            return result;
        }

        private static int[] NumbersIn(IEnumerable<SymbolChange> symbols, int category)
            => [.. symbols.Where(s => Category(s.Number) == category).Select(s => s.Number)];
    }
}

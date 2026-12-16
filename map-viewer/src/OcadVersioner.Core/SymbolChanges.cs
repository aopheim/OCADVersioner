using System;
using System.Collections.Generic;
using System.Linq;

using OcadVersioner.Ocd;

namespace OcadVersioner.Core
{
    /// <summary>
    /// What happened to one symbol between two versions of a map: what the symbol
    /// filter's badge says about it.
    /// </summary>
    /// <param name="Number">OCAD's symbol number times 1000, e.g. 101000 for 101.0.</param>
    /// <param name="Name">The symbol's description, from the newer version if it has the symbol.</param>
    /// <param name="Added">Objects with this symbol that only the newer version has.</param>
    /// <param name="Removed">Objects with this symbol that only the older version has.</param>
    /// <param name="DefinitionChanged">
    /// The symbol itself was edited, added or deleted - true even when no object
    /// with it moved, since every one of them may now look different.
    /// </param>
    /// <param name="InOlder">The older version defines the symbol.</param>
    /// <param name="InNewer">The newer version defines the symbol.</param>
    public sealed record SymbolChange(int Number, string Name, int Added, int Removed,
                                      bool DefinitionChanged, bool InOlder, bool InNewer)
    {
        public bool HasChanges => Added > 0 || Removed > 0 || DefinitionChanged;
    }

    /// <summary>
    /// Objects added and removed between two versions, over every symbol: what the
    /// version list shows for a release.
    /// </summary>
    public sealed record ChangeTotals(int Added, int Removed);

    /// <summary>
    /// Counts, per symbol, the objects only one of two versions has.
    /// </summary>
    /// <remarks>
    /// Objects are compared as an unordered collection per symbol, with no notion of
    /// identity: an edited object is one that left (the old shape) and one that
    /// arrived (the new), and an object moved to another symbol leaves the one and
    /// arrives in the other. That is all a badge needs, and it cannot be fooled by
    /// OCAD reusing index slots or by copies sharing a creation date.
    ///
    /// "The same" is <see cref="ContentComparer"/>'s, the merge tool's definition,
    /// with no tolerance: what OCAD rewrites on its own (dates, the colour field of
    /// symbol objects) is ignored, anything else is a change. So a nudge too small
    /// for the change overlay to show still counts here.
    /// </remarks>
    public static class SymbolChanges
    {
        private static readonly ContentComparer Exact = new(toleranceUnits: 0);

        /// <summary>Every symbol either version defines or uses, in number order.</summary>
        public static IReadOnlyList<SymbolChange> Between(OcadFile older, OcadFile newer)
        {
            ArgumentNullException.ThrowIfNull(older);
            ArgumentNullException.ThrowIfNull(newer);

            Dictionary<int, OcadSymbol> olderSymbols = BySymbolNumber(older.Symbols);
            Dictionary<int, OcadSymbol> newerSymbols = BySymbolNumber(newer.Symbols);
            ILookup<int, OcadObject> olderObjects = older.Objects.ToLookup(o => o.Symbol);
            ILookup<int, OcadObject> newerObjects = newer.Objects.ToLookup(o => o.Symbol);

            IEnumerable<int> numbers = olderSymbols.Keys
                .Concat(newerSymbols.Keys)
                .Concat(olderObjects.Select(g => g.Key))
                .Concat(newerObjects.Select(g => g.Key))
                .Distinct()
                .Order();

            List<SymbolChange> changes = [];
            foreach (int number in numbers) {
                olderSymbols.TryGetValue(number, out OcadSymbol before);
                newerSymbols.TryGetValue(number, out OcadSymbol after);
                (int added, int removed) = CountDifferences(olderObjects[number], newerObjects[number]);

                bool definitionChanged = before is null || after is null
                    ? before is not null || after is not null
                    : !Exact.Same(before, after);

                changes.Add(new SymbolChange(number, (after ?? before)?.Description ?? "",
                                             added, removed, definitionChanged,
                                             InOlder: before is not null, InNewer: after is not null));
            }

            return changes;
        }

        /// <summary>
        /// The symbol filter's badges added up: every +N and every −N, so the
        /// version list and the filter can never disagree.
        /// </summary>
        public static ChangeTotals Totals(IEnumerable<SymbolChange> symbols)
        {
            ArgumentNullException.ThrowIfNull(symbols);

            int added = 0, removed = 0;
            foreach (SymbolChange symbol in symbols) {
                added += symbol.Added;
                removed += symbol.Removed;
            }

            return new ChangeTotals(added, removed);
        }

        /// <summary>
        /// Objects only the newer version has, and objects only the older one has,
        /// matching like with like and each object at most once.
        /// </summary>
        private static (int Added, int Removed) CountDifferences(IEnumerable<OcadObject> older,
                                                                  IEnumerable<OcadObject> newer)
        {
            // Bucketed by hash, so a layer of thousands of contours is not compared
            // pair by pair. Same() settles collisions.
            Dictionary<int, List<OcadObject>> unmatched = [];
            int removed = 0;
            foreach (OcadObject obj in older) {
                int hash = Exact.HashOf(obj);
                if (!unmatched.TryGetValue(hash, out List<OcadObject> bucket))
                    unmatched[hash] = bucket = [];
                bucket.Add(obj);
                removed++;
            }

            int added = 0;
            foreach (OcadObject obj in newer) {
                if (unmatched.TryGetValue(Exact.HashOf(obj), out List<OcadObject> bucket)) {
                    int match = bucket.FindIndex(candidate => Exact.Same(candidate, obj));
                    if (match >= 0) {
                        bucket.RemoveAt(match);
                        removed--;
                        continue;
                    }
                }

                added++;
            }

            return (added, removed);
        }

        /// <summary>
        /// The symbols by number. A file should not define a number twice; if one
        /// does, the first definition stands, as in OCAD's own symbol box.
        /// </summary>
        private static Dictionary<int, OcadSymbol> BySymbolNumber(IEnumerable<OcadSymbol> symbols)
        {
            Dictionary<int, OcadSymbol> byNumber = [];
            foreach (OcadSymbol symbol in symbols)
                byNumber.TryAdd(symbol.Number, symbol);
            return byNumber;
        }
    }
}

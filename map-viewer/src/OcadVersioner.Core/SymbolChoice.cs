using System;
using System.Collections.Generic;

namespace OcadVersioner.Core
{
    /// <summary>
    /// The symbols the change overlay is narrowed to, and when a new choice of
    /// them rebuilds it.
    /// </summary>
    /// <remarks>
    /// Choosing symbols is several clicks in a row, and building the overlay
    /// takes a second, so a choice waits for the clicking to <see cref="Pause"/>,
    /// and only the last choice of a run is built (<see cref="Choose"/> hands
    /// out a ticket, and only the latest is honoured). The overlay is built for
    /// what is chosen when building starts; what it was built for is kept
    /// (<see cref="Shown"/>), so a choice made while it builds is still known to
    /// be waiting, and a choice already on screen is not built again.
    ///
    /// The page's to act on: this holds no timer and builds nothing. The
    /// choice is kept when the maps compared change, and is not kept when the
    /// page is reloaded.
    /// </remarks>
    public sealed class SymbolChoice
    {
        /// <summary>
        /// How long to wait after a click before rebuilding: picking three
        /// contour symbols should cost one build, not three.
        /// </summary>
        public static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(500);

        private static readonly IReadOnlySet<int> Nothing = new HashSet<int>();

        /// <summary>The ticket of the latest choice; older ones are not built.</summary>
        private int latest;

        /// <summary>The chosen symbol numbers times 1000; empty for the whole map.</summary>
        public IReadOnlySet<int> Selected { get; private set; } = Nothing;

        /// <summary>The symbols the overlay on screen was built for; null while none is.</summary>
        public IReadOnlySet<int> Shown { get; private set; }

        /// <summary>Whether the overlay on screen was built for the symbols chosen now.</summary>
        public bool ShowsSelection => Shown is not null && Shown.SetEquals(Selected);

        /// <summary>Takes a new choice, superseding any still waiting.</summary>
        /// <returns>The ticket to ask <see cref="ShouldShow"/> with once the pause is over.</returns>
        public int Choose(IReadOnlySet<int> chosen)
        {
            Selected = chosen is null ? Nothing : new HashSet<int>(chosen);
            return ++latest;
        }

        /// <summary>
        /// Whether to build the overlay for the choice with this ticket now, once
        /// the pause after it is over - and again when the page is free to.
        /// </summary>
        /// <remarks>
        /// Not if a newer choice has come since, or there is nothing to compare,
        /// or the overlay already shows the choice. Choosing symbols with the
        /// overlay off is asking for it - there is nothing else a choice could be
        /// for - but clearing the choice with it off asks for nothing.
        /// </remarks>
        /// <param name="overlayOn">Whether the overlay is on, so this means turning it on if not.</param>
        public bool ShouldShow(int ticket, bool available, bool overlayOn)
            => ticket == latest
            && available
            && (overlayOn ? !ShowsSelection : Selected.Count > 0);

        /// <summary>
        /// The overlay is being built: what to build it for. Until
        /// <see cref="Built"/>, nothing on screen counts as showing a choice.
        /// </summary>
        public IReadOnlySet<int> Building()
        {
            Shown = null;
            return Selected;
        }

        /// <summary>The overlay is built for <paramref name="building"/>, from <see cref="Building"/>.</summary>
        /// <param name="overlayOn">Whether it was built on; off, nothing is on screen.</param>
        public void Built(IReadOnlySet<int> building, bool overlayOn)
            => Shown = overlayOn ? building : null;

        /// <summary>Building failed, so nothing is on screen. The choice stays.</summary>
        public void Failed() => Shown = null;

        /// <summary>
        /// The page is starting over - another project, say. The choice stays,
        /// as it does across versions; a rebuild still waiting is for maps that
        /// are gone.
        /// </summary>
        public void Reset()
        {
            Shown = null;
            latest++;
        }
    }
}

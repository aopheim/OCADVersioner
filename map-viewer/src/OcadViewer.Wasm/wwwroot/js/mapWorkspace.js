/* Where the three halves of "show a version in a pane" are wired together.
 *
 * The composition root for the viewer, and the only module the Blazor component
 * talks to. It is here, and only here, that reading a file, parsing it in .NET and
 * putting it on a Leaflet map meet each other - each of which is a module that
 * knows nothing about the other two.
 *
 * Map bytes are read here and handed straight to the renderer. C# only says which
 * map it wants and where its bytes are: a path in the project folder (parse), or
 * a file input the user chose a file in (showFile).
 *
 * What is parsed is held in one place: the tile source's store. This module keeps
 * no record of its own of what was loaded. The only thing it caches is the change
 * mask, and that is tagged with the load ids of the two parses it was made from,
 * so it goes stale by itself when either is read again.
 */

import { readBytes } from './projectFolder.js';
import { createTileSource } from './mapTiles.js';
import { createSyncedMaps } from './leafletViewport.js';
import { paint, coverage } from './changeMask.js';

/**
 * Resolves once the browser has painted what the page holds now. One animation
 * frame runs just before a paint, so the second comes after it. A tab in the
 * background runs no frames at all, hence the timeout: nobody is looking there,
 * and the page should not sit busy until they come back.
 */
function nextPaint() {
    return new Promise(resolve => {
        requestAnimationFrame(() => requestAnimationFrame(resolve));
        setTimeout(resolve, 100);
    });
}

/**
 * Builds the viewer over two elements.
 * @returns {Promise<{parse: Function, draw: Function, showFile: Function, showChanges: Function,
 *                    setMapVisible: Function, reset: Function,
 *                    showing: Function, stats: object, dispose: Function}>}
 */
export async function createWorkspace(leftEl, rightEl) {
    const tiles = await createTileSource();
    const view = createSyncedMaps(leftEl, rightEl, tiles.render,
                                  { sources: tiles.backgroundSources(), tiles: tiles.backgroundTiles });

    /* Change masks for one pair of parses, one per symbol selection: the bytes,
     * the plan they were drawn to, the image painted from them and how much they
     * cover. Kept because computing one means rendering both whole maps, while
     * turning the overlay off and on again, or going back to a selection just
     * left, should cost nothing. At most MASKS_KEPT, the least recently shown
     * going first: a mask can be tens of megabytes. */
    const MASKS_KEPT = 3;
    const masks = new Map();

    /* The mask last asked for - the one on screen while the overlay is on. */
    let changes = null;

    function forgetMask(fullKey) {
        const mask = masks.get(fullKey);
        if (mask?.url) URL.revokeObjectURL(mask.url);
        masks.delete(fullKey);
    }

    function forgetChanges() {
        for (const fullKey of [...masks.keys()]) forgetMask(fullKey);
        changes = null;
    }

    /** The same selection always gives the same key, whatever order it came in. */
    function selectionKey(symbols) {
        return [...(symbols ?? [])].sort((a, b) => a - b).join(',');
    }

    /**
     * Names the two parses a mask would be made from, or null if either is not
     * held. Two masks with the same key were drawn from the same parses.
     */
    function maskKey(olderName, newerName) {
        const older = tiles.describe(olderName);
        const newer = tiles.describe(newerName);
        return older.ok && newer.ok
            ? `${olderName}#${older.loadId}|${newerName}#${newer.loadId}`
            : null;
    }

    /**
     * Takes the overlay off the screen and shows every map, because what is
     * drawn no longer matches it.
     *
     * A hidden map would otherwise stay hidden under no overlay at all - or
     * under the last pair's - until the page has built the new one, which can
     * take seconds. The page puts both back with showChanges and setMapVisible
     * once it has; the cached mask, if still valid, is kept for that.
     */
    function takeDownOverlay() {
        view.clearOverlays();
        view.hideMap(null);
    }

    /** Drops the mask, and takes it off the screen, if its parses have changed. */
    function dropStaleChanges() {
        if (changes && changes.key !== maskKey(changes.older, changes.newer)) {
            takeDownOverlay();
            forgetChanges();
        }
    }

    /**
     * Which pane is showing a version, found by name rather than by position.
     * Asking the viewport keeps this working if the panes are ever swapped.
     */
    function sideShowing(versionName) {
        const showing = view.showing();
        return Object.keys(showing).find(side => showing[side] === versionName) ?? null;
    }

    /**
     * Makes sure a map is parsed, wherever its bytes come from.
     *
     * @param read async () => ({ fileName, bytes }); only called when the map
     *             has to be (re)parsed
     * @returns the parse summary
     */
    async function parseFrom(mapName, read, reload) {
        if (!reload && tiles.isLoaded(mapName))
            return tiles.describe(mapName);

        const { fileName, bytes } = await read();
        const info = tiles.load(mapName, fileName, bytes);

        if (!info.ok)
            throw new Error(info.error ?? `Could not read ${fileName}.`);

        dropStaleChanges();
        return info;
    }

    /** Puts a parsed map in a pane; resolves once the pane has drawn it. */
    function draw(side, mapName) {
        // A different version in a pane makes a different pair: the overlay on
        // screen is the last pair's changes, not these.
        if (view.showing()[side] !== mapName)
            takeDownOverlay();

        return view.show(side, mapName, tiles.describe(mapName));
    }

    return {
        /**
         * Makes sure a version from the project folder is parsed, reading it
         * only if it has to. Parsing and drawing are separate calls so the page
         * can say which is happening, and can stop between them when the mapper
         * has already picked something else.
         *
         * @param versionName the name the map is held under
         * @param path where its file is, relative to the project folder
         * @param reload true when the file can have changed since it was read
         * @returns the parse summary
         */
        parse(versionName, path, reload) {
            return parseFrom(versionName, async () => ({
                fileName: path.split('/').pop(),
                bytes: await readBytes(path)
            }), reload);
        },

        /**
         * Puts a parsed map in a pane.
         *
         * @param side a pane name, passed through to the viewport
         * @returns resolved when the pane has drawn it, or when another map
         *          takes the pane first
         */
        draw,

        /**
         * Shows the file chosen in an <input type="file"> on one side.
         *
         * The element is passed rather than the file because a File cannot
         * cross into .NET - and should not: map bytes go straight from the
         * browser to the renderer. Always re-read, since the same input can
         * hold a different file each time it is asked.
         *
         * @param mapName the name the map is held under
         * @param input the file input element
         * @returns the parse summary
         */
        async showFile(side, mapName, input) {
            const file = input?.files?.[0];
            if (!file)
                throw new Error('No file was chosen.');

            /* Emptied once the file is in hand, because a browser only fires
             * 'change' when the choice differs from what the input holds - and
             * choosing the same file again, after saving it in OCAD, is exactly
             * how a user reloads it. */
            input.value = '';

            const info = await parseFrom(mapName, async () => ({
                fileName: file.name,
                bytes: new Uint8Array(await file.arrayBuffer())
            }), true);

            draw(side, mapName);
            return info;
        },

        /**
         * Shows where the two versions differ, as a tinted overlay.
         *
         * On the newer side only. The change is a property of the newer map -
         * this is what was done to it - and tinting the older one as well would
         * cover the very pixels you turn to it to see.
         *
         * @param symbols symbol numbers times 1000 to compare alone; empty or
         *        missing for the whole map
         * @returns what was drawn, for reporting: size, pixel counts, timings
         */
        async showChanges(olderName, newerName, show, symbols = []) {
            if (!show) {
                view.clearOverlays();
                return { shown: false };
            }

            const key = maskKey(olderName, newerName);
            if (!key)
                throw new Error(`${olderName} and ${newerName} are not both loaded.`);

            const fullKey = `${key}|${selectionKey(symbols)}`;
            let computedMs = 0;

            if (masks.has(fullKey)) {
                // Touched, so the least recently shown is the first to go.
                changes = masks.get(fullKey);
                masks.delete(fullKey);
                masks.set(fullKey, changes);
            }
            else {
                // Masks of another pair of parses will not be asked for again.
                for (const [other, mask] of [...masks])
                    if (mask.key !== key) forgetMask(other);

                const plan = tiles.planChangeMask(olderName, newerName);
                if (!plan.ok)
                    throw new Error(plan.error ?? `Cannot measure ${olderName} against ${newerName}.`);

                const started = performance.now();
                const mask = tiles.renderChangeMask(olderName, newerName, plan, [...(symbols ?? [])]);
                computedMs = performance.now() - started;

                if (!mask)
                    throw new Error('One of the two versions is no longer loaded.');

                changes = {
                    key, older: olderName, newer: newerName, plan, mask,
                    covered: coverage(mask, plan),
                    url: await paint(mask, plan)
                };
                masks.set(fullKey, changes);

                while (masks.size > MASKS_KEPT)
                    forgetMask(masks.keys().next().value);
            }

            const side = sideShowing(newerName);
            if (!side)
                throw new Error(`${newerName} is not on screen.`);

            view.clearOverlays();
            view.setOverlay(side, changes.url, {
                minX: changes.plan.minX, minY: changes.plan.minY,
                maxX: changes.plan.maxX, maxY: changes.plan.maxY
            });

            return {
                shown: true,
                width: changes.plan.width,
                height: changes.plan.height,
                computedMs: Math.round(computedMs),
                shownPixels: changes.covered.shown,
                totalPixels: changes.covered.total
            };
        },

        /**
         * Per symbol, what changed between two parsed versions, for the symbol
         * filter: every symbol either defines or uses, in number order.
         *
         * Kept by the store once worked out. Working it out takes about a second
         * and holds the page's only thread, so the first time a frame is let
         * through first: the spinner, progress line or overlay the page has just
         * put up is on screen while it waits, instead of a page that looks hung.
         * @returns {Promise<object[] | null>} null when either cannot be read object by object
         */
        async symbolChanges(olderName, newerName) {
            if (!tiles.hasSymbolChanges(olderName, newerName))
                await nextPaint();
            return tiles.symbolChanges(olderName, newerName);
        },

        /**
         * Objects added and removed between two parsed versions, for the
         * version list. Worked out from the same kept list as symbolChanges, so
         * it costs nothing more once the filter has been opened; the first time,
         * a frame is let through first for the same reason.
         * @param {string | null} olderName null when nothing comes before newerName
         * @returns {Promise<{added: number, removed: number} | null>}
         */
        async changeTotals(olderName, newerName) {
            if (olderName === null || !tiles.hasSymbolChanges(olderName, newerName))
                await nextPaint();
            return tiles.changeTotals(olderName, newerName);
        },

        /**
         * Shows or hides the newer map under the change overlay. Only that one:
         * the overlay is painted on it, and the older map beside it is what the
         * changes are read against.
         *
         * Found by name, so the pane follows the newer map wherever it is shown.
         * Every other pane's map is shown.
         */
        setMapVisible(newerName, visible) {
            view.hideMap(visible ? null : sideShowing(newerName));
        },

        /**
         * Forgets every parsed map and change mask, for when a different
         * project folder is opened. Version names are only unique within one
         * project - every project has a "V1".
         */
        reset() {
            view.hideMap(null);
            view.clearOverlays();
            forgetChanges();
            tiles.clear();
            view.refit();
        },

        showing: () => view.showing(),

        /** The background menus' words, in the page's language. */
        setBackgroundLabels: labels => view.setBackgroundLabels(labels),

        stats: view.stats,

        dispose() {
            forgetChanges();
            view.dispose();
            tiles.dispose();
        }
    };
}

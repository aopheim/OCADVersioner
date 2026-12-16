/* The small amount of Bootstrap that is not driven by markup alone.
 *
 * Modals, dropdowns and dismissals work from data-bs-* attributes, but popovers
 * have to be constructed. The Angular app has the popover markup and never
 * initialises it - the attempt is still commented out in its settings component,
 * because importing Popover on its own broke a dropdown elsewhere. We load the
 * whole bundle, so the constructor is simply there to call.
 */

/**
 * Shows a modal from code.
 *
 * The Angular app does this by clicking a hidden button, with a comment saying
 * no other way was found without jQuery. There is one: Bootstrap's own API, which
 * is already loaded. The modal's data-bs-backdrop and data-bs-keyboard attributes
 * still apply, so a static modal stays static.
 */
export function showModal(id) {
    const element = document.getElementById(id);
    if (!element || !globalThis.bootstrap?.Modal) return false;

    globalThis.bootstrap.Modal.getOrCreateInstance(element).show();
    return true;
}

/**
 * Holds on to a modal's element so the modal can be torn down with its component.
 *
 * Blazor's router follows an in-app link such as href="about" without a reload,
 * and removes the modal's markup with the page. Bootstrap's backdrop, though, is
 * appended to <body>, as are the modal-open class and the overflow it sets to
 * stop scrolling; left alone they stay behind and cover the next page.
 *
 * By the time the component's DisposeAsync runs the element is out of the
 * document and getElementById finds nothing, so the handle keeps it from while
 * it was still there. Hiding then removes the backdrop and resets <body>, and
 * works on a detached element because these modals have no fade, so Bootstrap
 * tidies up synchronously.
 */
export function trackModal(id) {
    const element = document.getElementById(id);
    if (!element) return null;

    return {
        dispose() {
            const modal = globalThis.bootstrap?.Modal.getInstance(element);
            modal?.hide();
            modal?.dispose();
        }
    };
}

export function hideModal(id) {
    const element = document.getElementById(id);
    if (!element || !globalThis.bootstrap?.Modal) return false;

    // getInstance, not getOrCreateInstance: hiding a modal that was never shown
    // would otherwise construct one just to tell it to do nothing.
    globalThis.bootstrap.Modal.getInstance(element)?.hide();
    return true;
}

/**
 * Calls back into .NET whenever a modal finishes hiding.
 *
 * A modal closes four ways - the button, the X, the backdrop and Escape - and
 * only the first two are clicks a component can handle. Bootstrap raises this
 * event for all of them, which is the only place a draft can be discarded once
 * rather than four times.
 */
export function onModalHidden(id, dotNetRef) {
    const element = document.getElementById(id);
    if (!element) return false;

    element.addEventListener('hidden.bs.modal', () => {
        // The component may be gone by the time this fires on a page that
        // navigated away; losing the callback is not worth an error.
        dotNetRef.invokeMethodAsync('OnHidden').catch(() => { });
    });

    return true;
}

/**
 * Calls back into .NET whenever a modal starts to show, so a component can
 * reload its draft from what is saved: a value can change while the modal is
 * closed - the start dialog sets the language - and a draft kept from before
 * would show the old value and write it back on Save.
 */
export function onModalShow(id, dotNetRef) {
    const element = document.getElementById(id);
    if (!element) return false;

    element.addEventListener('show.bs.modal', () => {
        dotNetRef.invokeMethodAsync('OnShow').catch(() => { });
    });

    return true;
}

export function initPopovers(root) {
    const Popover = globalThis.bootstrap?.Popover;
    if (!Popover) return 0;

    const triggers = (root ?? document).querySelectorAll('[data-bs-toggle="popover"]');
    let created = 0;

    for (const trigger of triggers) {
        // getOrCreateInstance rather than new: this runs again on re-render, and a
        // second instance on the same element leaves a popover that never closes.
        Popover.getOrCreateInstance(trigger);
        created++;
    }

    return created;
}

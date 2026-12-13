(() => {
    "use strict";

    const storageKey = "spp.pendingScrollRestoration";

    function saveScrollPosition() {
        try {
            const activeElement = document.activeElement;
            const anchorElement = activeElement instanceof Element
                ? activeElement.closest("[data-scroll-anchor]")
                : null;

            const state = {
                path: window.location.pathname,
                scrollY: window.scrollY,
                anchor: anchorElement?.getAttribute("data-scroll-anchor") || null,
                savedAt: Date.now()
            };

            window.sessionStorage.setItem(storageKey, JSON.stringify(state));
        } catch {
            // Scroll restoration is a convenience; it must never block a form.
        }
    }

    document.addEventListener("submit", (event) => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement)) return;

        // All local GET/POST form submissions should preserve the current view.
        saveScrollPosition();
    }, true);

    function restoreScrollPosition() {
        let state;

        try {
            const saved = window.sessionStorage.getItem(storageKey);
            if (!saved) return;

            state = JSON.parse(saved);
            if (!state || state.path !== window.location.pathname) return;

            window.sessionStorage.removeItem(storageKey);
        } catch {
            try {
                window.sessionStorage.removeItem(storageKey);
            } catch {
                // Ignore unavailable session storage.
            }
            return;
        }

        const restore = () => {
            const maxScroll = Math.max(
                0,
                document.documentElement.scrollHeight - window.innerHeight
            );
            const targetScroll = Math.max(0, Math.min(Number(state.scrollY) || 0, maxScroll));

            window.scrollTo({
                top: targetScroll,
                left: 0,
                behavior: "instant"
            });
        };

        // Wait until Razor-rendered content is laid out before restoring.
        window.requestAnimationFrame(() => {
            window.requestAnimationFrame(restore);
        });
    }

    if ("scrollRestoration" in window.history) {
        window.history.scrollRestoration = "manual";
    }

    window.addEventListener("pageshow", restoreScrollPosition);
})();

(() => {
    "use strict";

    if (window.matchMedia("(prefers-reduced-motion: reduce)").matches) return;

    const container = document.querySelector(".page-content");
    if (!container) return;

    const selector = [
        ".page-title-row",
        ".welcome-row",
        ".stats-grid > *",
        ".panel",
        ".notice",
        ".two-column > *",
        ".quick-links > a",
        ".model-lab-chart-card"
    ].join(",");

    let observer = null;
    if ("IntersectionObserver" in window) {
        observer = new IntersectionObserver(entries => {
            for (const entry of entries) {
                if (!entry.isIntersecting) continue;
                entry.target.classList.add("is-visible");
                observer.unobserve(entry.target);
            }
        }, { threshold: 0.08, rootMargin: "0px 0px -24px 0px" });
    }

    function revealWithin(root) {
        if (!(root instanceof Element)) return;

        const candidates = [];
        if (root.matches(selector)) candidates.push(root);
        candidates.push(...root.querySelectorAll(selector));

        candidates.forEach((element, index) => {
            if (element.dataset.motionReveal === "true") return;
            element.dataset.motionReveal = "true";
            element.classList.add("motion-reveal");
            element.style.setProperty("--motion-delay", `${Math.min(index, 5) * 55}ms`);

            if (observer) observer.observe(element);
            else element.classList.add("is-visible");
        });
    }

    revealWithin(container);

    // The workspace swaps page markup without a full navigation; observe new panels too.
    const mutationObserver = new MutationObserver(records => {
        for (const record of records) {
            for (const node of record.addedNodes) revealWithin(node);
        }
    });
    mutationObserver.observe(container, { childList: true, subtree: true });
})();

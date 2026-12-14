(() => {
    "use strict";

    const reduceMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    const container = document.querySelector(".page-content");
    document.documentElement.classList.add("ui-motion-ready");

    const revealSelector = [
        ".page-title-row",
        ".welcome-row",
        ".stats-grid > *",
        ".panel",
        ".notice",
        ".two-column > *",
        ".quick-launch-card",
        ".roadmap-list > div",
        ".forecast-metric-card",
        ".forecast-legacy-metric",
        ".prediction-metric-card",
        ".assignment-card",
        ".attempt-row",
        ".category-item",
        ".model-lab-chart-card",
        ".model-lab-summary-grid > div"
    ].join(",");

    let revealObserver = null;
    if (!reduceMotion && "IntersectionObserver" in window) {
        revealObserver = new IntersectionObserver(entries => {
            for (const entry of entries) {
                if (!entry.isIntersecting) continue;
                entry.target.classList.add("is-visible");
                revealObserver.unobserve(entry.target);
            }
        }, { threshold: 0.08, rootMargin: "0px 0px -24px 0px" });
    }

    const counterObserver = !reduceMotion && "IntersectionObserver" in window
        ? new IntersectionObserver(entries => {
            for (const entry of entries) {
                if (!entry.isIntersecting) continue;
                animateCounter(entry.target);
                counterObserver.unobserve(entry.target);
            }
        }, { threshold: 0.65 })
        : null;

    function revealWithin(root) {
        if (!(root instanceof Element)) return;

        const candidates = [];
        if (root.matches(revealSelector)) candidates.push(root);
        candidates.push(...root.querySelectorAll(revealSelector));

        candidates.forEach((element, index) => {
            if (element.dataset.motionReveal === "true") return;
            element.dataset.motionReveal = "true";
            element.classList.add("motion-reveal");
            element.style.setProperty("--motion-delay", `${Math.min(index, 5) * 55}ms`);

            if (revealObserver) revealObserver.observe(element);
            else element.classList.add("is-visible");
        });
    }

    function animateCounter(element) {
        if (!(element instanceof HTMLElement) || element.dataset.counted === "true") return;
        const original = element.textContent.trim();
        if (!/^\d+$/.test(original)) return;

        const target = Number(original);
        if (!Number.isFinite(target) || target <= 0) {
            element.dataset.counted = "true";
            return;
        }

        element.dataset.counted = "true";
        if (reduceMotion) return;

        const duration = 820;
        let startedAt = 0;
        element.textContent = "0";

        function frame(timestamp) {
            if (!startedAt) startedAt = timestamp;
            const progress = Math.min(1, (timestamp - startedAt) / duration);
            const eased = 1 - Math.pow(1 - progress, 3);
            const value = Math.round(target * eased);
            element.textContent = value.toLocaleString("ru-RU");
            if (progress < 1) {
                window.requestAnimationFrame(frame);
            } else {
                element.textContent = original;
            }
        }

        window.requestAnimationFrame(frame);
    }

    function initCounters(root) {
        if (!(root instanceof Element)) return;
        const candidates = [];
        if (root.matches("[data-count-up='true']")) candidates.push(root);
        candidates.push(...root.querySelectorAll("[data-count-up='true']"));

        for (const element of candidates) {
            if (element.dataset.countReady === "true") continue;
            element.dataset.countReady = "true";
            if (counterObserver) counterObserver.observe(element);
            else animateCounter(element);
        }
    }

    const carouselApis = new Set();
    function initCarousel(carousel) {
        if (!(carousel instanceof Element) || carousel.dataset.carouselReady === "true") return;
        const track = carousel.querySelector("[data-carousel-track]");
        if (!track) return;

        const slides = Array.from(track.children).filter(child => child.matches("[data-carousel-slide]"));
        if (slides.length === 0) return;

        carousel.dataset.carouselReady = "true";
        if (!track.id) track.id = `spp-carousel-${Math.random().toString(36).slice(2, 9)}`;
        track.setAttribute("aria-roledescription", "карусель");

        slides.forEach((slide, index) => {
            slide.setAttribute("role", "group");
            slide.setAttribute("aria-roledescription", "слайд");
            slide.setAttribute("aria-label", `${index + 1} из ${slides.length}`);
        });

        const controls = carousel.querySelector("[data-carousel-controls]");
        const previous = carousel.querySelector("[data-carousel-prev]");
        const next = carousel.querySelector("[data-carousel-next]");
        const status = carousel.querySelector("[data-carousel-status]");
        const progress = carousel.querySelector("[data-carousel-progress]");
        const dots = carousel.querySelector("[data-carousel-dots]");

        for (const button of [previous, next]) {
            if (button) button.setAttribute("aria-controls", track.id);
        }

        function visibleCount() {
            const value = Number.parseInt(getComputedStyle(track).getPropertyValue("--carousel-visible"), 10);
            return Math.max(1, Number.isFinite(value) ? value : 1);
        }

        function anchors() {
            const visible = visibleCount();
            const pages = Math.max(1, Math.ceil(slides.length / visible));
            const lastStart = Math.max(0, slides.length - visible);
            return Array.from({ length: pages }, (_, page) => Math.min(page * visible, lastStart));
        }

        function offsetFor(index) {
            const trackRect = track.getBoundingClientRect();
            const slideRect = slides[index].getBoundingClientRect();
            return Math.max(0, track.scrollLeft + slideRect.left - trackRect.left);
        }

        function currentPage(anchorIndices) {
            let bestPage = 0;
            let bestDistance = Number.POSITIVE_INFINITY;
            anchorIndices.forEach((index, page) => {
                const distance = Math.abs(track.scrollLeft - offsetFor(index));
                if (distance < bestDistance) {
                    bestDistance = distance;
                    bestPage = page;
                }
            });
            return bestPage;
        }

        function goToPage(page) {
            const pageAnchors = anchors();
            const boundedPage = Math.max(0, Math.min(pageAnchors.length - 1, page));
            const behavior = reduceMotion ? "auto" : "smooth";
            track.scrollTo({ left: offsetFor(pageAnchors[boundedPage]), behavior });
        }

        function renderControls() {
            const pageAnchors = anchors();
            const canScroll = track.scrollWidth > track.clientWidth + 3 && pageAnchors.length > 1;
            const page = currentPage(pageAnchors);

            if (controls) controls.hidden = !canScroll;
            if (dots) {
                dots.hidden = !canScroll;
                if (canScroll && dots.children.length !== pageAnchors.length) {
                    dots.replaceChildren();
                    pageAnchors.forEach((_, index) => {
                        const dot = document.createElement("button");
                        dot.type = "button";
                        dot.className = "carousel-dot";
                        dot.setAttribute("aria-label", `Перейти к странице ${index + 1}`);
                        dot.addEventListener("click", () => goToPage(index));
                        dots.append(dot);
                    });
                }
            }

            if (status) {
                status.textContent = `${String(page + 1).padStart(2, "0")} / ${String(pageAnchors.length).padStart(2, "0")}`;
            }
            if (previous) previous.disabled = !canScroll || page === 0;
            if (next) next.disabled = !canScroll || page === pageAnchors.length - 1;
            if (progress) progress.style.width = `${((page + 1) / pageAnchors.length) * 100}%`;

            if (dots) {
                Array.from(dots.children).forEach((dot, index) => {
                    dot.classList.toggle("active", index === page);
                    dot.setAttribute("aria-current", index === page ? "true" : "false");
                });
            }
        }

        previous?.addEventListener("click", () => {
            const page = currentPage(anchors());
            goToPage(page - 1);
        });
        next?.addEventListener("click", () => {
            const page = currentPage(anchors());
            goToPage(page + 1);
        });

        track.addEventListener("keydown", event => {
            if (event.key !== "ArrowLeft" && event.key !== "ArrowRight") return;
            event.preventDefault();
            const page = currentPage(anchors());
            goToPage(page + (event.key === "ArrowRight" ? 1 : -1));
        });

        let scrollFrame = 0;
        track.addEventListener("scroll", () => {
            if (scrollFrame) return;
            scrollFrame = window.requestAnimationFrame(() => {
                scrollFrame = 0;
                renderControls();
            });
        }, { passive: true });

        const api = { element: carousel, update: renderControls };
        carouselApis.add(api);
        renderControls();
    }

    function initCarousels(root) {
        if (!(root instanceof Element)) return;
        if (root.matches("[data-ui-carousel]")) initCarousel(root);
        root.querySelectorAll("[data-ui-carousel]").forEach(initCarousel);
    }

    if (container) {
        container.classList.add("page-arrive");
        revealWithin(container);
        initCounters(container);
        initCarousels(container);

        const mutationObserver = new MutationObserver(records => {
            let topLevelContentChanged = false;
            for (const record of records) {
                if (record.target === container && record.addedNodes.length > 0) {
                    topLevelContentChanged = true;
                }
                for (const node of record.addedNodes) {
                    if (!(node instanceof Element)) continue;
                    revealWithin(node);
                    initCounters(node);
                    initCarousels(node);
                }
            }

            if (topLevelContentChanged && !container.classList.contains("page-refresh")) {
                container.classList.remove("page-refresh");
                void container.offsetWidth;
                container.classList.add("page-refresh");
                window.setTimeout(() => container.classList.remove("page-refresh"), 430);
            }
        });
        mutationObserver.observe(container, { childList: true, subtree: true });
    }

    window.addEventListener("resize", () => {
        for (const api of carouselApis) {
            if (!api.element.isConnected) carouselApis.delete(api);
            else api.update();
        }
    }, { passive: true });

    // A compact ripple confirms button interaction without changing form semantics.
    document.addEventListener("pointerdown", event => {
        const button = event.target instanceof Element
            ? event.target.closest(".btn, .carousel-arrow")
            : null;
        if (!button || button.hasAttribute("disabled")) return;

        const rect = button.getBoundingClientRect();
        const ripple = document.createElement("span");
        ripple.className = "ui-ripple";
        const size = Math.max(rect.width, rect.height) * 1.35;
        ripple.style.width = `${size}px`;
        ripple.style.height = `${size}px`;
        ripple.style.left = `${event.clientX - rect.left - size / 2}px`;
        ripple.style.top = `${event.clientY - rect.top - size / 2}px`;
        button.append(ripple);
        ripple.addEventListener("animationend", () => ripple.remove(), { once: true });
    }, { passive: true });

    // Give long-running posts immediate visual feedback while the AJAX request is in flight.
    document.addEventListener("submit", event => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement) || form.dataset.noMotion === "true") return;
        form.setAttribute("aria-busy", "true");
        const submitter = event.submitter;
        if (submitter instanceof HTMLElement && !submitter.hasAttribute("disabled")) {
            submitter.classList.add("is-loading");
        }
    }, true);
})();
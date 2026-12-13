(() => {
    "use strict";

    const pageContentSelector = ".page-content";
    let requestInProgress = false;

    function buildRequestUrl(action, formData) {
        const url = new URL(action, window.location.href);

        for (const [key, value] of formData.entries()) {
            url.searchParams.delete(key);
            if (typeof value === "string") {
                url.searchParams.append(key, value);
            }
        }

        return url;
    }

    function getCanonicalUrl(rawUrl) {
        const url = new URL(rawUrl, window.location.href);
        url.searchParams.delete("handler");
        return url;
    }

    function preserveDetailsState(currentContent) {
        return Array.from(currentContent.querySelectorAll("details"))
            .map(details => details.open);
    }

    function runPageScripts(parsedDocument) {
        const scripts = Array.from(parsedDocument.querySelectorAll("script:not([src])"));

        for (const oldScript of scripts) {
            if (oldScript.type && oldScript.type !== "text/javascript") continue;

            const script = document.createElement("script");
            script.textContent = oldScript.textContent || "";
            document.body.appendChild(script);
            script.remove();
        }
    }

    function renderPage(html, rawUrl, updateHistory = true) {
        const parsedDocument = new DOMParser().parseFromString(html, "text/html");
        const newContent = parsedDocument.querySelector(pageContentSelector);
        const currentContent = document.querySelector(pageContentSelector);

        if (!newContent || !currentContent) return false;

        const previousScrollY = window.scrollY;
        const detailsState = preserveDetailsState(currentContent);
        currentContent.innerHTML = newContent.innerHTML;

        // The document itself has not navigated; keep the exact viewport position
        // after replacing the workspace markup.
        window.scrollTo({ top: previousScrollY, left: 0, behavior: "auto" });

        const newTitle = parsedDocument.querySelector("title");
        if (newTitle) document.title = newTitle.textContent || document.title;

        const newSection = parsedDocument.querySelector(".topbar strong");
        const currentSection = document.querySelector(".topbar strong");
        if (newSection && currentSection) {
            currentSection.textContent = newSection.textContent;
        }

        const newDetails = currentContent.querySelectorAll("details");
        newDetails.forEach((details, index) => {
            if (index < detailsState.length) details.open = detailsState[index];
        });

        const canonicalUrl = getCanonicalUrl(rawUrl);
        if (canonicalUrl.origin !== window.location.origin) return false;

        if (updateHistory) {
            history.replaceState(
                {
                    ...(history.state && typeof history.state === "object" ? history.state : {}),
                    sppAjaxPage: true,
                    scrollY: window.scrollY
                },
                "",
                window.location.href
            );
            history.pushState(
                { sppAjaxPage: true, scrollY: window.scrollY },
                "",
                canonicalUrl.href
            );
        } else {
            history.replaceState(
                {
                    ...(history.state && typeof history.state === "object" ? history.state : {}),
                    sppAjaxPage: true
                },
                "",
                canonicalUrl.href
            );
        }

        runPageScripts(parsedDocument);
        return true;
    }

    async function loadUrlWithoutNavigation(url, scrollY = null) {
        const response = await fetch(url, {
            method: "GET",
            credentials: "same-origin",
            headers: { "Accept": "text/html" }
        });

        if (!response.ok) throw new Error("Не удалось загрузить страницу.");
        const html = await response.text();

        if (!renderPage(html, response.url || url, false)) {
            window.location.reload();
            return;
        }

        if (typeof scrollY === "number") {
            window.scrollTo({ top: scrollY, left: 0, behavior: "auto" });
        }
    }

    async function submitFormWithoutNavigation(form, submitter) {
        if (form.dataset.ajaxSubmitting === "true" || requestInProgress) return;
        form.dataset.ajaxSubmitting = "true";
        requestInProgress = true;

        const method = (
            submitter?.getAttribute("formmethod") ||
            form.getAttribute("method") ||
            "GET"
        ).toUpperCase();

        const action = submitter?.getAttribute("formaction") || form.action || window.location.href;
        const formData = submitter
            ? new FormData(form, submitter)
            : new FormData(form);

        const requestUrl = method === "GET"
            ? buildRequestUrl(action, formData)
            : new URL(action, window.location.href);

        const options = {
            method,
            credentials: "same-origin",
            headers: { "Accept": "text/html" }
        };

        if (method !== "GET" && method !== "HEAD") {
            options.body = formData;
        }

        try {
            const response = await fetch(requestUrl.href, options);
            const html = await response.text();

            if (!renderPage(html, response.url || requestUrl.href)) {
                window.location.assign(response.url || requestUrl.href);
                return;
            }

            if (!response.ok) {
                const currentContent = document.querySelector(pageContentSelector);
                if (currentContent && !currentContent.querySelector(".notice-warning")) {
                    const warning = document.createElement("div");
                    warning.className = "notice notice-warning";
                    warning.textContent = "Сервер вернул ошибку при обработке действия.";
                    currentContent.prepend(warning);
                }
            }
        } catch (error) {
            // Keep normal form submission as a fallback if fetch itself is unavailable.
            if (form.isConnected) {
                form.dataset.ajaxSubmitting = "false";
                HTMLFormElement.prototype.submit.call(form);
                return;
            }
            console.error("Не удалось выполнить действие без перезагрузки страницы:", error);
        } finally {
            requestInProgress = false;
        }
    }

    document.addEventListener("submit", event => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement)) return;
        if (form.target && form.target !== "_self") return;
        if (form.dataset.noAjax === "true") return;
        if (form.enctype === "multipart/form-data") return;

        const action = new URL(
            event.submitter?.getAttribute("formaction") || form.action || window.location.href,
            window.location.href
        );

        if (action.origin !== window.location.origin) return;

        event.preventDefault();
        void submitFormWithoutNavigation(form, event.submitter || null);
    }, true);

    window.addEventListener("popstate", event => {
        void loadUrlWithoutNavigation(window.location.href, event.state?.scrollY ?? 0)
            .catch(() => window.location.reload());
    });

    try {
        sessionStorage.removeItem("spp.pendingScrollRestoration");
    } catch {
        // Ignore unavailable session storage.
    }

    const initialState = history.state && typeof history.state === "object"
        ? history.state
        : {};
    history.replaceState(
        { ...initialState, sppAjaxPage: true, scrollY: window.scrollY },
        "",
        window.location.href
    );
})();
/* Turns the book one spread at a time. Without script the page is the complete list. */
"use strict";
(() => {
    const book = document.querySelector("ol.book");
    const controls = document.querySelector(".book-controls");
    if (!book || !controls) return;
    const sheets = Array.from(book.querySelectorAll(":scope > li.sheet"));
    const previous = controls.querySelector('[data-testid="book-previous"]');
    const next = controls.querySelector('[data-testid="book-next"]');
    const status = controls.querySelector('[data-testid="book-status"]');
    const wide = window.matchMedia("(min-width: 800px)");
    const still = window.matchMedia("(prefers-reduced-motion: reduce)");
    const turnFallback = 700;

    let page = 0;       // index of a sheet in view; kept when the window changes width
    let overlays = [];
    let timer = 0;

    /* Wide: page 1 alone, then 2|3, 4|5, and the last page alone. */
    const spreadCount = () => wide.matches ? Math.floor(sheets.length / 2) + 1 : sheets.length;
    const spreadOf = index => wide.matches ? Math.ceil(index / 2) : index;
    const pagesOf = spread => (wide.matches ? [2 * spread - 1, 2 * spread] : [spread])
        .filter(index => index >= 0 && index < sheets.length);

    function finish() {
        clearTimeout(timer);
        overlays.forEach(element => element.remove());
        overlays = [];
        sheets.forEach(sheet => sheet.classList.remove("slide-next", "slide-previous", "arriving"));
    }

    function render() {
        const shown = pagesOf(spreadOf(page));
        sheets.forEach((sheet, index) => sheet.hidden = !shown.includes(index));
        shown.forEach(index => {
            const leaf = sheets[index].querySelector(".leaf");
            /* A page with more text than fits can be reached and scrolled with the keyboard. */
            if (leaf.scrollHeight > leaf.clientHeight + 1) {
                leaf.tabIndex = 0;
                leaf.setAttribute("role", "region");
                leaf.setAttribute("aria-label", status.dataset.region.replace("{0}", index + 1));
            }
            else unfocusable(leaf);
        });

        const template = shown.length === 2 ? status.dataset.two : status.dataset.one;
        const values = shown.map(index => index + 1).concat(sheets.length);
        const text = template.replace(/\{(\d)\}/g, (_, place) => values[place]);
        /* Writing the same text again would be announced again. */
        if (status.textContent !== text) status.textContent = text;

        const first = spreadOf(page) === 0;
        const last = spreadOf(page) === spreadCount() - 1;
        const focused = document.activeElement;
        previous.disabled = first;
        next.disabled = last;
        /* A disabled button drops the focus; hand it to the other one. */
        if (focused === previous && first) next.focus();
        if (focused === next && last) previous.focus();
    }

    function unfocusable(leaf) {
        ["tabindex", "role", "aria-label"].forEach(name => leaf.removeAttribute(name));
    }

    function copy(index) {
        const leaf = sheets[index].querySelector(".leaf").cloneNode(true);
        unfocusable(leaf);
        return leaf;
    }

    /* An overlay over the left or right half of the open book. */
    function overlay(name, side, box) {
        const element = document.createElement("li");
        element.className = name;
        element.setAttribute("aria-hidden", "true");
        const width = book.clientWidth / 2;
        element.style.left = (side === "left" ? 0 : width) + "px";
        element.style.top = box.top + "px";
        element.style.width = width + "px";
        element.style.height = box.height + "px";
        overlays.push(element);
        return element;
    }

    function face(name, side, index) {
        const element = document.createElement("div");
        element.className = "face " + name;
        element.dataset.side = side;
        if (index !== undefined) element.append(copy(index));
        return element;
    }

    function turnLeaf(from, forward) {
        const to = pagesOf(spreadOf(page));
        const side = forward ? "right" : "left";
        const other = forward ? "left" : "right";
        const on = (pages, wanted) => pages.find(index => sheets[index].dataset.side === wanted);
        const box = { top: sheets[to[0]].offsetTop, height: sheets[to[0]].offsetHeight };

        /* The other half keeps its old page, or stays empty, until the leaf lands on it. */
        const arriving = on(to, other);
        if (arriving !== undefined) sheets[arriving].classList.add("arriving");
        const kept = on(from, other);
        if (kept !== undefined) {
            const under = overlay("under", other, box);
            under.dataset.side = other;
            under.append(copy(kept));
        }

        const turn = overlay("turn " + (forward ? "next" : "previous"), side, box);
        turn.append(face("front", side, on(from, side)), face("back", other, on(to, other)));
        book.append(...overlays);
        turn.getBoundingClientRect();   // lay out the start position before turning
        turn.classList.add("turning");
        turn.addEventListener("transitionend", event => { if (event.target === turn) finish(); });
        timer = setTimeout(finish, turnFallback);
    }

    function go(index) {
        finish();   // input during a turn ends it at once
        const target = Math.max(0, Math.min(index, sheets.length - 1));
        const from = pagesOf(spreadOf(page));
        const forward = spreadOf(target) > spreadOf(page);
        if (spreadOf(target) === spreadOf(page)) return;
        page = target;
        render();
        pagesOf(spreadOf(page)).forEach(shown => sheets[shown].querySelector(".leaf").scrollTop = 0);
        if (still.matches) return;
        if (wide.matches) turnLeaf(from, forward);
        else sheets[page].classList.add(forward ? "slide-next" : "slide-previous");
    }

    function step(direction) {
        const spread = Math.max(0, Math.min(spreadOf(page) + direction, spreadCount() - 1));
        go(pagesOf(spread)[0]);
    }

    previous.addEventListener("click", () => step(-1));
    next.addEventListener("click", () => step(1));

    document.addEventListener("keydown", event => {
        if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
        if (event.target.closest("input, select, textarea, [contenteditable]")) return;
        const actions = {
            ArrowLeft: () => step(-1),
            ArrowRight: () => step(1),
            PageUp: () => step(-1),
            PageDown: () => step(1),
            Home: () => go(0),
            End: () => go(sheets.length - 1)
        };
        if (!Object.hasOwn(actions, event.key)) return;
        /* On a focused long page these keys scroll it; the arrows still turn. */
        if (!event.key.startsWith("Arrow") && event.target.closest(".leaf")) return;
        event.preventDefault();
        actions[event.key]();
    });

    const relayout = () => { finish(); render(); };
    wide.addEventListener("change", relayout);
    window.addEventListener("resize", relayout);

    book.classList.add("is-paged");
    controls.hidden = false;
    render();
})();

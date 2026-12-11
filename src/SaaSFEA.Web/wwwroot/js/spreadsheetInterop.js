// Thin ES-module JS interop for SaaSFEA high-density SpreadsheetGrid keyboard navigation,
// Excel/TSV/CSV clipboard copy & paste, and virtualized cell focus management.

const gridRegistry = new WeakMap();

export function registerGrid(gridEl, dotNetRef) {
    unregisterGrid(gridEl);
    if (!gridEl || !dotNetRef) {
        return;
    }

    const state = {
        dotNetRef,
        cachedCopyText: "",
    };

    const onKeyDown = (e) => {
        if (!e.target) {
            return;
        }

        // Allow native interaction inside inline header unit dropdowns and toolbar controls.
        if (e.target.closest(".ez-ss-unit-select") || e.target.closest(".ez-ss-toolbar")) {
            return;
        }

        const editorEl = e.target.closest("[data-ss-editor='true']");
        const ctrl = !!(e.ctrlKey || e.metaKey);

        if (editorEl) {
            const tag = editorEl.tagName.toLowerCase();
            if (tag === "input") {
                if (e.key === "Tab" || e.key === "Enter" || e.key === "Escape" || e.key === "ArrowUp" || e.key === "ArrowDown") {
                    e.preventDefault();
                    dotNetRef.invokeMethodAsync("HandleEditorKeyDownAsync", e.key, !!e.shiftKey, ctrl, editorEl.value ?? "");
                }
            } else if (tag === "select") {
                if (e.key === "Tab" || e.key === "Enter" || e.key === "Escape") {
                    e.preventDefault();
                    dotNetRef.invokeMethodAsync("HandleEditorKeyDownAsync", e.key, !!e.shiftKey, ctrl, editorEl.value ?? "");
                }
            }
            return;
        }

        // Only intercept grid navigation keys when focus is inside the grid table/scroll region.
        if (!e.target.closest(".ez-ss-scroll-wrap")) {
            return;
        }

        const navKeys = new Set([
            "ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight",
            "Tab", "Enter", "Home", "End", "PageUp", "PageDown",
            "F2", "Delete", "Backspace", " "
        ]);

        if (navKeys.has(e.key)) {
            e.preventDefault();
            dotNetRef.invokeMethodAsync("HandleGridKeyDownAsync", e.key, !!e.shiftKey, ctrl, !!e.altKey);
            return;
        }

        if (ctrl && !e.altKey) {
            const lower = e.key.toLowerCase();
            if (lower === "d" || lower === "a") {
                e.preventDefault();
                dotNetRef.invokeMethodAsync("HandleGridKeyDownAsync", lower, !!e.shiftKey, true, false);
                return;
            }
        }

        if (e.key.length === 1 && !ctrl && !e.altKey) {
            e.preventDefault();
            dotNetRef.invokeMethodAsync("HandleGridKeyDownAsync", e.key, !!e.shiftKey, false, false);
        }
    };

    const onCopy = (e) => {
        if (!e.target || !e.target.closest(".ez-ss-scroll-wrap")) {
            return;
        }

        // When actively editing an input with text selected, preserve standard text copy.
        const editorEl = e.target.closest("[data-ss-editor='true']");
        if (editorEl && editorEl.tagName.toLowerCase() === "input") {
            const start = editorEl.selectionStart ?? 0;
            const end = editorEl.selectionEnd ?? 0;
            if (end > start) {
                return;
            }
        }

        if (e.clipboardData) {
            e.preventDefault();
            e.clipboardData.setData("text/plain", state.cachedCopyText ?? "");
            dotNetRef.invokeMethodAsync("NotifySelectionCopied");
        }
    };

    const onPaste = (e) => {
        if (!e.target || !e.target.closest(".ez-ss-scroll-wrap")) {
            return;
        }

        const text = (e.clipboardData && e.clipboardData.getData("text/plain")) || "";
        const editorEl = e.target.closest("[data-ss-editor='true']");

        // Single-line paste inside an active text editor should edit only that input's text.
        if (editorEl && editorEl.tagName.toLowerCase() === "input") {
            const isMultiCell = text.includes("\t") || text.includes("\n") || text.includes("\r");
            if (!isMultiCell) {
                return;
            }
        }

        e.preventDefault();
        dotNetRef.invokeMethodAsync("HandlePasteTextAsync", text);
    };

    const onWindowMouseUp = () => {
        dotNetRef.invokeMethodAsync("EndRangeDrag");
    };

    gridEl.addEventListener("keydown", onKeyDown);
    gridEl.addEventListener("copy", onCopy);
    gridEl.addEventListener("paste", onPaste);
    window.addEventListener("mouseup", onWindowMouseUp);

    state.cleanup = () => {
        gridEl.removeEventListener("keydown", onKeyDown);
        gridEl.removeEventListener("copy", onCopy);
        gridEl.removeEventListener("paste", onPaste);
        window.removeEventListener("mouseup", onWindowMouseUp);
    };

    gridRegistry.set(gridEl, state);
}

export function unregisterGrid(gridEl) {
    if (!gridEl) {
        return;
    }

    const existing = gridRegistry.get(gridEl);
    if (existing) {
        existing.cleanup();
        gridRegistry.delete(gridEl);
    }
}

export function setCachedCopyText(gridEl, text) {
    if (!gridEl) {
        return;
    }

    const state = gridRegistry.get(gridEl);
    if (state) {
        state.cachedCopyText = text ?? "";
    }
}

export function focusCell(gridEl, scrollEl, row, col, rowHeightPx = 28) {
    if (!gridEl) {
        return;
    }

    const selector = `[data-ss-cell="${row}:${col}"]`;
    const cell = gridEl.querySelector(selector);
    if (cell) {
        cell.focus({ preventScroll: false });
        cell.scrollIntoView({ block: "nearest", inline: "nearest" });
        return;
    }

    // Virtualized target row is outside rendered overscan; scroll container first then focus.
    if (scrollEl) {
        const targetTop = Math.max(0, row * rowHeightPx - (scrollEl.clientHeight * 0.4));
        scrollEl.scrollTop = targetTop;
        requestAnimationFrame(() => {
            const mountedCell = gridEl.querySelector(selector);
            if (mountedCell) {
                mountedCell.focus({ preventScroll: true });
            }
        });
    }
}

export function focusEditor(gridEl, row, col, selectAll = true) {
    if (!gridEl) {
        return;
    }

    const editor = gridEl.querySelector(`[data-ss-editor-cell="${row}:${col}"]`);
    if (!editor) {
        return;
    }

    editor.focus({ preventScroll: false });
    if (editor.tagName.toLowerCase() === "input" && editor.type !== "checkbox") {
        if (selectAll && typeof editor.select === "function") {
            editor.select();
        } else if (typeof editor.setSelectionRange === "function") {
            const len = (editor.value || "").length;
            editor.setSelectionRange(len, len);
        }
    }
}

export function scrollRowIntoView(gridEl, scrollEl, rowIndex, rowHeightPx = 28) {
    if (!gridEl || !scrollEl || rowIndex < 0) {
        return;
    }

    const rowEl = gridEl.querySelector(`tr[data-ss-row-index="${rowIndex}"]`);
    if (rowEl) {
        rowEl.scrollIntoView({ block: "nearest", inline: "nearest" });
        return;
    }

    const targetTop = Math.max(0, rowIndex * rowHeightPx - (scrollEl.clientHeight * 0.4));
    scrollEl.scrollTop = targetTop;
}

export async function writeClipboardText(text) {
    if (navigator.clipboard && typeof navigator.clipboard.writeText === "function") {
        await navigator.clipboard.writeText(text ?? "");
        return true;
    }

    return false;
}

export async function readClipboardText() {
    if (navigator.clipboard && typeof navigator.clipboard.readText === "function") {
        return await navigator.clipboard.readText();
    }

    return null;
}

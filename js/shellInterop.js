// Thin ES-module JS interop for SaaSFEA shell file downloads, input triggers, and keyboard shortcuts.

let keyHandler = null;

export function downloadTextFile(filename, content, mimeType = "application/json") {
    const blob = new Blob([content], { type: mimeType });
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = filename;
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
    setTimeout(() => URL.revokeObjectURL(url), 1000);
}

export function triggerElementClick(elementId) {
    const el = document.getElementById(elementId);
    if (el) {
        el.click();
    }
}

export function registerKeyboardShortcuts(dotNetRef) {
    unregisterKeyboardShortcuts();
    keyHandler = (e) => {
        const tag = (e.target && e.target.tagName) ? e.target.tagName.toLowerCase() : "";
        const isEditingText = tag === "input" || tag === "textarea" || tag === "select" || (e.target && e.target.isContentEditable);

        if ((e.ctrlKey || e.metaKey) && !e.altKey) {
            const key = e.key.toLowerCase();
            if (key === "z" && !isEditingText) {
                e.preventDefault();
                dotNetRef.invokeMethodAsync(e.shiftKey ? "HandleShortcutRedo" : "HandleShortcutUndo");
            } else if (key === "y" && !isEditingText) {
                e.preventDefault();
                dotNetRef.invokeMethodAsync("HandleShortcutRedo");
            } else if (key === "s") {
                e.preventDefault();
                dotNetRef.invokeMethodAsync("HandleShortcutSave");
            }
        }
    };
    window.addEventListener("keydown", keyHandler);
}

export function unregisterKeyboardShortcuts() {
    if (keyHandler) {
        window.removeEventListener("keydown", keyHandler);
        keyHandler = null;
    }
}

export function printReport() {
    if (typeof window !== "undefined" && typeof window.print === "function") {
        window.print();
    }
}

export async function copyPlainText(text) {
    if (typeof navigator !== "undefined" && navigator.clipboard && typeof navigator.clipboard.writeText === "function") {
        await navigator.clipboard.writeText(text ?? "");
        return true;
    }
    return false;
}

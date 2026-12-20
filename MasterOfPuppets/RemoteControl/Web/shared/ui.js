import { h } from "/vendor/preact/index.js";

/** Short-lived messages, newest last. */
export function Toasts({ toasts }) {
    return h("div", { id: "toasts", "aria-live": "polite" },
        (toasts || []).map(t => h("div", { key: t.id, class: "toast " + (t.kind || "") }, t.message)));
}

let toastSequence = 0;

/** Adds a toast to `component.state.toasts` and removes it after a few seconds. */
export function pushToast(component, message, kind = "", durationMs = 3000) {
    const id = ++toastSequence;
    component.setState(s => ({ toasts: [...(s.toasts || []), { id, message, kind }] }));
    setTimeout(() => component.setState(s => ({ toasts: (s.toasts || []).filter(t => t.id !== id) })), durationMs);
}

/** On/off switch with a label. */
export function Switch({ checked, onChange, label, title }) {
    return h("label", { class: "switch", title },
        h("input", { type: "checkbox", checked: !!checked, onChange: e => onChange(e.currentTarget.checked) }),
        h("span", null),
        label);
}

export function Empty({ children }) {
    return h("div", { class: "empty" }, children);
}

/** Copies text, falling back to a hidden textarea where the clipboard API is blocked (plain http). */
export async function copyText(text) {
    try {
        await navigator.clipboard.writeText(text);
        return true;
    } catch {
        const area = document.createElement("textarea");
        area.value = text;
        area.style.position = "fixed";
        area.style.opacity = "0";
        document.body.appendChild(area);
        area.select();
        const ok = document.execCommand("copy");
        area.remove();
        return ok;
    }
}

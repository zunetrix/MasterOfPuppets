// Macros tab: filter by name, number or tag; run (with optional inline vars) on every client.
import { Component, h } from "/vendor/preact/index.js";

import { Empty } from "/shared/ui.js";

export class MacrosPanel extends Component {
    constructor() {
        super();
        this.state = { filter: "", tag: "", varsOpen: {}, vars: {}, running: {} };
    }

    componentDidMount() {
        window.addEventListener("keydown", this.onKey);
    }

    componentWillUnmount() {
        window.removeEventListener("keydown", this.onKey);
    }

    // "/" jumps to the filter while this tab is shown
    onKey = e => {
        if (!this.props.active || e.key !== "/" || /^(INPUT|TEXTAREA|SELECT)$/.test(document.activeElement?.tagName)) return;
        e.preventDefault();
        this.filterInput?.focus();
    };

    async run(macro) {
        const vars = (this.state.vars[macro.index] || "").trim();
        this.setState(s => ({ running: { ...s.running, [macro.index]: true } }));
        await this.props.run(macro.name, vars);
        this.setState(s => ({ running: { ...s.running, [macro.index]: false } }));
    }

    render({ macros, current, reload }, s) {
        const f = s.filter.trim().toLowerCase();
        const tags = [...new Set(macros.flatMap(m => m.tags || []))].sort((a, b) => a.localeCompare(b));
        const items = macros.filter(m =>
            (!s.tag || (m.tags || []).includes(s.tag)) &&
            (!f || m.name.toLowerCase().includes(f) || String(m.index + 1) === f || (m.tags || []).some(t => t.toLowerCase().includes(f))));

        return h("div", { class: "card" },
            h("div", { class: "card-head" },
                h("h2", null, "Macros"),
                h("div", { class: "head-actions" },
                    h("input", {
                        ref: el => { this.filterInput = el; },
                        class: "search", type: "search", placeholder: "Filter by name, number or tag  ( / )", value: s.filter,
                        onInput: e => this.setState({ filter: e.currentTarget.value }),
                    }),
                    h("button", { class: "btn btn-ghost btn-sm", title: "Reload the list", onClick: reload }, "↻"))),
            tags.length ? h("div", { class: "tag-bar" },
                h("button", { class: "pill" + (!s.tag ? " active" : ""), onClick: () => this.setState({ tag: "" }) }, "All"),
                tags.map(t => h("button", {
                    key: t, class: "pill" + (s.tag === t ? " active" : ""), onClick: () => this.setState({ tag: s.tag === t ? "" : t }),
                }, t))) : null,
            items.length === 0
                ? h(Empty, null, macros.length ? "No macro matches." : "No macros yet (or not connected).")
                : h("div", { class: "macro-list" },
                    items.map(m => {
                        const open = s.varsOpen[m.index];
                        return h("div", { key: m.index, class: "macro" + (current && current === m.name ? " running" : "") },
                            h("span", { class: "m-idx" }, "#" + (m.index + 1)),
                            h("span", { class: "m-name", title: m.name },
                                m.name,
                                (m.tags || []).length ? h("span", { class: "m-tags" }, m.tags.map(t => h("span", { key: t, class: "tag" }, t))) : null),
                            h("span", { class: "m-run" },
                                open ? h("input", {
                                    class: "m-vars", type: "text", spellcheck: false, placeholder: "-var=$emote=/clap",
                                    value: s.vars[m.index] || "",
                                    onInput: e => { const v = e.currentTarget.value; this.setState(st => ({ vars: { ...st.vars, [m.index]: v } })); },
                                    onKeyDown: e => { if (e.key === "Enter") this.run(m); },
                                }) : null,
                                h("button", {
                                    class: "btn btn-ghost btn-sm", title: "Inline variables for this run",
                                    onClick: () => this.setState(st => ({ varsOpen: { ...st.varsOpen, [m.index]: !open } })),
                                }, "$"),
                                h("button", { class: "btn btn-primary btn-sm", disabled: s.running[m.index], onClick: () => this.run(m) }, "▶ Run")));
                    })));
    }
}

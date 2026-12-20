// Commands tab: every slash command with its notes and examples; a click puts it in the console.
import { Component, h } from "/vendor/preact/index.js";

import { Empty } from "/shared/ui.js";

export class ReferencePanel extends Component {
    constructor() {
        super();
        this.state = { filter: "" };
    }

    render({ commands, pick }, s) {
        const f = s.filter.trim().toLowerCase();
        const items = (commands || []).filter(c =>
            !f || c.command.toLowerCase().includes(f) || (c.notes || "").toLowerCase().includes(f) || (c.group || "").toLowerCase().includes(f));
        const groups = new Map();
        for (const c of items) {
            if (!groups.has(c.group)) groups.set(c.group, []);
            groups.get(c.group).push(c);
        }

        return h("div", { class: "card" },
            h("div", { class: "card-head" },
                h("h2", null, "Commands"),
                h("div", { class: "head-actions" },
                    h("input", {
                        class: "search", type: "search", placeholder: "Filter commands", value: s.filter,
                        onInput: e => this.setState({ filter: e.currentTarget.value }),
                    }))),
            h("p", { class: "muted small" }, "Click a command to put it in the console."),
            items.length === 0
                ? h(Empty, null, commands?.length ? "No command matches." : "Not connected.")
                : h("div", { class: "ref-list" },
                    [...groups].map(([group, list]) => h("div", { key: group, class: "ref-group" },
                        h("h3", null, group),
                        list.map(c => h("div", {
                            key: c.command, class: "ref-item", role: "button", tabIndex: 0,
                            onClick: () => pick(c.insert),
                            onKeyDown: e => { if (e.key === "Enter") pick(c.insert); },
                        },
                            h("div", { class: "r-cmd" }, c.command),
                            c.notes ? h("div", { class: "r-notes" }, c.notes.trim()) : null,
                            c.example && c.example.trim() !== c.command.trim() ? h("pre", null, c.example.trim()) : null))))));
    }
}

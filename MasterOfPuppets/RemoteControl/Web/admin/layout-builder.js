// Layout builder (ported from the emote board's): sections -> columns (relative width) -> blocks (rows x cols)
// -> slots (one button id each). Works on the board draft; the editor's Save sends it.
import { Component, h } from "/vendor/preact/index.js";

import { iconUrl } from "/shared/icons.js";
import { Switch } from "/shared/ui.js";

const MAX_COLUMNS = 6;
const MAX_ROWS = 12;
const MAX_COLS = 12;
const MAX_WIDTH = 4;
const PALETTE_MAX = 400;

const clone = v => JSON.parse(JSON.stringify(v));
const uid = prefix => `${prefix}_${Math.random().toString(36).slice(2, 8)}`;
const clamp = (v, min, max, fallback) => {
    const n = parseInt(v, 10);
    return Number.isNaN(n) ? fallback : Math.max(min, Math.min(max, n));
};

const newBlock = (rows = 4, cols = 2) => ({ id: uid("b"), title: "", rows, cols, slots: new Array(rows * cols).fill(null) });
const newColumn = () => ({ id: uid("c"), width: 1, blocks: [newBlock()] });
const newSection = (columns = 2) => ({ id: uid("s"), title: "", columns: Array.from({ length: columns }, newColumn) });

function move(list, from, to) {
    if (to < 0 || to >= list.length) return;
    const [item] = list.splice(from, 1);
    list.splice(to, 0, item);
}

function withNewIds(node) {
    const copy = clone(node);
    (function walk(n) {
        if (n && typeof n === "object") {
            if (typeof n.id === "string") n.id = uid(n.id.charAt(0) || "x");
            Object.values(n).forEach(walk);
        }
    })(copy);
    return copy;
}

const hasButtons = block => block.slots.some(v => v != null);

export class LayoutBuilder extends Component {
    constructor() {
        super();
        this.state = { selected: null, search: "", category: "all", dropAt: null };
        this.drag = null; // { type: "cmd", id } | { type: "slot", s, c, b, i }
    }

    /** Changes the layout through a copy and hands it to the editor. */
    change(fn) {
        const layout = clone(this.props.layout || { enabled: false, defaultView: false, sections: [] });
        layout.sections = layout.sections || [];
        if (fn(layout) === false) return;
        this.props.onChange(layout);
    }

    block(layout, s, c, b) {
        return layout.sections[s]?.columns[c]?.blocks[b] || null;
    }

    setSlot(s, c, b, i, id) {
        this.change(l => {
            const block = this.block(l, s, c, b);
            if (!block || i < 0 || i >= block.slots.length) return false;
            block.slots[i] = id == null ? null : Number(id);
        });
    }

    // next empty slot after the one just filled, so palette clicks fill a block in order
    selectNextEmpty(layout, pos) {
        const block = this.block(layout, pos.s, pos.c, pos.b);
        if (block) {
            for (let i = pos.i + 1; i < block.slots.length; i++) {
                if (block.slots[i] == null) return { ...pos, i };
            }
        }
        return null;
    }

    paletteClick(id) {
        const sel = this.state.selected;
        if (!sel) return;
        const layout = clone(this.props.layout);
        const block = this.block(layout, sel.s, sel.c, sel.b);
        if (!block) return;
        block.slots[sel.i] = id;
        this.props.onChange(layout);
        this.setState({ selected: this.selectNextEmpty(layout, sel) });
    }

    resize(block, rows, cols) {
        const next = new Array(rows * cols).fill(null);
        let lost = 0;
        for (let r = 0; r < block.rows; r++) {
            for (let c = 0; c < block.cols; c++) {
                const v = block.slots[r * block.cols + c];
                if (v == null) continue;
                if (r < rows && c < cols) next[r * cols + c] = v; else lost++;
            }
        }
        if (lost > 0 && !confirm(`${lost} button(s) are outside the new size and will be removed from this block. Continue?`)) return false;
        block.rows = rows;
        block.cols = cols;
        block.slots = next;
        return true;
    }

    // ---------- drag and drop ----------
    startDrag(e, payload) {
        this.drag = payload;
        e.dataTransfer.effectAllowed = "move";
        try { e.dataTransfer.setData("text/plain", JSON.stringify(payload)); } catch { /* ignore */ }
    }

    drop(to) {
        const drag = this.drag;
        this.drag = null;
        this.setState({ dropAt: null, selected: null });
        if (!drag) return;
        if (drag.type === "cmd") {
            this.setSlot(to.s, to.c, to.b, to.i, drag.id);
            return;
        }
        this.change(l => {
            const from = this.block(l, drag.s, drag.c, drag.b);
            const target = this.block(l, to.s, to.c, to.b);
            if (!from || !target) return false;
            const moving = from.slots[drag.i];
            from.slots[drag.i] = target.slots[to.i] ?? null; // swap
            target.slots[to.i] = moving ?? null;
        });
    }

    // ---------- render ----------
    render({ layout, actions }, st) {
        const l = layout || { enabled: false, defaultView: false, sections: [] };
        const byId = new Map(actions.map(a => [a.id, a]));
        return h("div", null,
            h("div", { class: "builder-toolbar" },
                h(Switch, { checked: l.enabled, label: "Show the Layout tab", onChange: v => this.change(x => { x.enabled = v; }) }),
                h(Switch, { checked: l.defaultView, label: "Open the board on it", onChange: v => this.change(x => { x.defaultView = v; }) }),
                h("span", { class: "spacer" }),
                h("button", { class: "btn btn-ghost btn-sm", onClick: () => this.change(x => { x.sections.push(newSection(2)); }) }, "+ Section")),
            h("p", { class: "muted small" },
                "Click an empty slot (it turns gold), then click buttons in the palette to fill it in order; or drag buttons onto slots. " +
                "Drag a filled slot onto another to swap them. Disabled buttons show as empty slots on the board."),
            h("div", { class: "builder" },
                this.renderPalette(actions),
                h("div", { class: "canvas" },
                    (l.sections || []).length === 0
                        ? h("div", { class: "builder-empty" },
                            h("p", null, "No layout yet. A layout is made of sections; each section has columns, each column holds blocks of rows × columns, and each slot holds one button."),
                            h("button", {
                                class: "btn btn-primary",
                                onClick: () => this.change(x => { x.sections.push(newSection(2)); x.enabled = true; }),
                            }, "Create starter: 2 columns with 4-row blocks"))
                        : l.sections.map((sec, s) => this.renderSection(sec, s, l.sections.length, byId)))));
    }

    renderPalette(actions) {
        const st = this.state;
        const q = st.search.trim().toLowerCase();
        const categories = [...new Set(actions.map(a => a.category || "General"))].sort();
        const items = actions.filter(a =>
            (st.category === "all" || (a.category || "General") === st.category) &&
            (!q || a.name.toLowerCase().includes(q) || a.command.toLowerCase().includes(q))).slice(0, PALETTE_MAX);
        return h("aside", { class: "palette" },
            h("input", { class: "search", type: "search", placeholder: st.selected ? "Search, then click to fill" : "Search buttons", value: st.search, onInput: e => this.setState({ search: e.currentTarget.value }), ref: el => { this.searchInput = el; } }),
            h("select", { value: st.category, onChange: e => this.setState({ category: e.currentTarget.value }) },
                h("option", { value: "all" }, "All categories"),
                categories.map(c => h("option", { key: c, value: c }, c))),
            h("div", { class: "palette-list" },
                items.length === 0 ? h("p", { class: "muted small" }, "No buttons match.") : items.map(a => {
                    const url = iconUrl(a.iconId);
                    return h("button", {
                        key: a.id, type: "button", draggable: true,
                        class: "palette-item" + (a.enabled ? "" : " off"),
                        title: `${a.name} (${a.command})` + (a.enabled ? "" : " — disabled: shows as an empty slot"),
                        onDragStart: e => this.startDrag(e, { type: "cmd", id: a.id }),
                        onClick: () => this.paletteClick(a.id),
                    },
                        url ? h("img", { src: url, alt: "", loading: "lazy", onError: e => { e.currentTarget.style.display = "none"; } }) : null,
                        h("span", null, h("span", null, a.name), h("span", { class: "p-cmd" }, a.command)));
                })));
    }

    renderSection(sec, s, total, byId) {
        const set = fn => this.change(l => fn(l.sections[s], l));
        return h("div", { key: sec.id, class: "b-section" },
            h("div", { class: "b-head" },
                h("span", { class: "b-tag" }, "Section " + (s + 1)),
                h("input", {
                    class: "b-title", type: "text", maxLength: 60, placeholder: "Section title (optional)", value: sec.title,
                    onInput: e => { const v = e.currentTarget.value; set(x => { x.title = v; }); },
                }),
                h("label", null, "Columns ",
                    h("select", {
                        value: sec.columns.length,
                        onChange: e => {
                            const n = clamp(e.currentTarget.value, 1, MAX_COLUMNS, sec.columns.length);
                            set(x => {
                                if (n < x.columns.length) {
                                    const removed = x.columns.slice(n);
                                    if (removed.some(col => col.blocks.some(hasButtons)) &&
                                        !confirm(`Removing ${removed.length} column(s) deletes their blocks and buttons. Continue?`)) return false;
                                    x.columns = x.columns.slice(0, n);
                                } else {
                                    while (x.columns.length < n) x.columns.push(newColumn());
                                }
                            });
                        },
                    }, Array.from({ length: MAX_COLUMNS }, (_, k) => h("option", { key: k, value: k + 1 }, k + 1)))),
                h("button", { class: "b-btn", title: "Move up", disabled: s === 0, onClick: () => this.change(l => move(l.sections, s, s - 1)) }, "↑"),
                h("button", { class: "b-btn", title: "Move down", disabled: s === total - 1, onClick: () => this.change(l => move(l.sections, s, s + 1)) }, "↓"),
                h("button", { class: "b-btn", title: "Duplicate section", onClick: () => this.change(l => { l.sections.splice(s + 1, 0, withNewIds(sec)); }) }, "⧉"),
                h("button", {
                    class: "b-btn danger", title: "Delete section",
                    onClick: () => { if (confirm("Delete this whole section (all its columns and blocks)?")) this.change(l => { l.sections.splice(s, 1); }); },
                }, "✕")),
            h("div", { class: "b-columns", style: { gridTemplateColumns: sec.columns.map(c => `minmax(0, ${c.width}fr)`).join(" ") } },
                sec.columns.map((col, c) => this.renderColumn(col, s, c, sec.columns.length, byId))));
    }

    renderColumn(col, s, c, total, byId) {
        const set = fn => this.change(l => fn(l.sections[s].columns[c], l.sections[s]));
        return h("div", { key: col.id, class: "b-column" },
            h("div", { class: "b-head" },
                h("span", { class: "b-tag" }, "Column " + (c + 1)),
                h("label", { title: "Relative width compared to the other columns" }, "Width ",
                    h("select", {
                        value: col.width,
                        onChange: e => { const v = clamp(e.currentTarget.value, 1, MAX_WIDTH, 1); set(x => { x.width = v; }); },
                    }, Array.from({ length: MAX_WIDTH }, (_, k) => h("option", { key: k, value: k + 1 }, (k + 1) + "×")))),
                h("span", { class: "spacer" }),
                h("button", { class: "b-btn", title: "Move left", disabled: c === 0, onClick: () => set((_, sec) => move(sec.columns, c, c - 1)) }, "←"),
                h("button", { class: "b-btn", title: "Move right", disabled: c === total - 1, onClick: () => set((_, sec) => move(sec.columns, c, c + 1)) }, "→")),
            col.blocks.map((blk, b) => this.renderBlock(blk, s, c, b, col.blocks.length, byId)),
            h("button", { class: "b-add", onClick: () => set(x => { x.blocks.push(newBlock()); }) }, "+ Add block"));
    }

    renderBlock(blk, s, c, b, total, byId) {
        const set = fn => this.change(l => fn(this.block(l, s, c, b), l.sections[s].columns[c]));
        return h("div", { key: blk.id, class: "b-block" },
            h("div", { class: "b-head" },
                h("span", { class: "b-tag" }, "Block"),
                h("input", {
                    class: "b-title", type: "text", maxLength: 60, placeholder: "Block title (optional)", value: blk.title,
                    onInput: e => { const v = e.currentTarget.value; set(x => { x.title = v; }); },
                }),
                h("label", null, "Rows ", h("input", {
                    type: "number", min: 1, max: MAX_ROWS, value: blk.rows,
                    onChange: e => { const v = clamp(e.currentTarget.value, 1, MAX_ROWS, blk.rows); set(x => this.resize(x, v, x.cols)); this.setState({ selected: null }); },
                })),
                h("label", null, "Cols ", h("input", {
                    type: "number", min: 1, max: MAX_COLS, value: blk.cols,
                    onChange: e => { const v = clamp(e.currentTarget.value, 1, MAX_COLS, blk.cols); set(x => this.resize(x, x.rows, v)); this.setState({ selected: null }); },
                })),
                h("button", { class: "b-btn", title: "Move up", disabled: b === 0, onClick: () => set((_, col) => move(col.blocks, b, b - 1)) }, "↑"),
                h("button", { class: "b-btn", title: "Move down", disabled: b === total - 1, onClick: () => set((_, col) => move(col.blocks, b, b + 1)) }, "↓"),
                h("button", { class: "b-btn", title: "Duplicate block", onClick: () => set((x, col) => { col.blocks.splice(b + 1, 0, withNewIds(x)); }) }, "⧉"),
                h("button", {
                    class: "b-btn", title: "Empty all slots",
                    onClick: () => { if (hasButtons(blk) && confirm("Remove all buttons from this block?")) set(x => { x.slots.fill(null); }); },
                }, "⌫"),
                h("button", {
                    class: "b-btn danger", title: "Delete block",
                    onClick: () => { if (!hasButtons(blk) || confirm("Delete this block and its buttons?")) set((_, col) => { col.blocks.splice(b, 1); }); },
                }, "✕")),
            h("div", { class: "b-grid", style: { gridTemplateColumns: `repeat(${blk.cols}, minmax(0, 1fr))` } },
                blk.slots.map((id, i) => this.renderSlot(id, { s, c, b, i }, byId))));
    }

    renderSlot(id, pos, byId) {
        const st = this.state;
        const same = p => p && p.s === pos.s && p.c === pos.c && p.b === pos.b && p.i === pos.i;
        const selected = same(st.selected);
        const dropping = same(st.dropAt);
        const dropProps = {
            onDragOver: e => {
                if (!this.drag) return;
                e.preventDefault();
                e.dataTransfer.dropEffect = "move";
                if (!dropping) this.setState({ dropAt: pos });
            },
            onDragLeave: () => { if (dropping) this.setState({ dropAt: null }); },
            onDrop: e => { e.preventDefault(); this.drop(pos); },
        };
        const key = `${pos.s}-${pos.c}-${pos.b}-${pos.i}`;

        if (id == null) {
            return h("div", {
                key, ...dropProps,
                class: "b-slot" + (selected ? " selected" : "") + (dropping ? " drop" : ""),
                title: "Empty slot: click to select, or drop a button here",
                onClick: () => { this.setState({ selected: selected ? null : pos }); if (!selected) this.searchInput?.focus(); },
            }, "+");
        }

        const action = byId.get(Number(id));
        const url = action ? iconUrl(action.iconId) : "";
        return h("div", {
            key, ...dropProps, draggable: true,
            class: "b-slot filled" + (!action ? " missing" : action.enabled ? "" : " off") + (selected ? " selected" : "") + (dropping ? " drop" : ""),
            title: action ? `${action.name} (${action.command})` + (action.enabled ? "" : " — disabled: empty on the board") : `Button #${id} no longer exists`,
            onDragStart: e => this.startDrag(e, { type: "slot", ...pos }),
            onClick: () => this.setState({ selected: selected ? null : pos }),
        },
            h("button", {
                class: "s-clear", title: "Clear slot",
                onClick: e => { e.stopPropagation(); this.setSlot(pos.s, pos.c, pos.b, pos.i, null); },
            }, "✕"),
            url ? h("img", { src: url, alt: "", loading: "lazy", draggable: false, onError: e => { e.currentTarget.style.display = "none"; } }) : null,
            h("span", { class: "s-name" }, action ? action.name : `Missing #${id}`));
    }
}

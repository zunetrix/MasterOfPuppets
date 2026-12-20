// Public board tab: buttons, appearance defaults, layout builder and embed. Changes stay in a draft until Save
// (one PUT /api/v1/board with everything).
import { Component, h } from "/vendor/preact/index.js";

import { iconUrl } from "/shared/icons.js";
import { Empty, Switch, copyText } from "/shared/ui.js";

import { LayoutBuilder } from "/admin/layout-builder.js";

const COLUMN_CHOICES = [["auto", "Auto-fit"], ["4", "4"], ["6", "6"], ["8", "8"], ["10", "10"], ["12", "12"]];
const DENSITY_CHOICES = [["compact", "Compact (most keys)"], ["standard", "Standard"], ["large", "Large (touch)"]];
const DISPLAY_CHOICES = [["all", "Icon and text"], ["text_only", "Text only"], ["icon_only", "Icon only"]];
const SUBTABS = [["buttons", "Buttons"], ["appearance", "Appearance"], ["layout", "Layout"], ["embed", "Embed"]];
const EDITABLE = ["enabled", "title", "columns", "categoryColumns", "density", "displayMode", "favorites", "embedOrigins", "layout", "actions"];

const clone = v => JSON.parse(JSON.stringify(v));
const editable = board => board ? JSON.stringify(EDITABLE.map(k => board[k])) : "";

function select(value, choices, onChange) {
    return h("select", { value, onChange: e => onChange(e.currentTarget.value) },
        choices.map(([v, label]) => h("option", { key: v, value: v }, label)));
}

export class BoardEditor extends Component {
    constructor() {
        super();
        this.state = {
            saved: null, draft: null, loading: false, saving: false, error: "",
            sub: "buttons", filter: "", add: { name: "", command: "", category: "", iconId: "" },
        };
    }

    componentDidMount() {
        window.addEventListener("beforeunload", this.onBeforeUnload);
        if (this.props.active) this.load();
    }

    componentWillUnmount() {
        window.removeEventListener("beforeunload", this.onBeforeUnload);
    }

    componentDidUpdate(prev) {
        const becameActive = this.props.active && !prev.active;
        const tokenChanged = this.props.token !== prev.token;
        if ((becameActive && !this.state.saved) || (tokenChanged && this.props.active)) this.load();
    }

    onBeforeUnload = e => {
        if (!this.isDirty()) return;
        e.preventDefault();
        e.returnValue = "";
    };

    isDirty() {
        return this.state.draft != null && editable(this.state.draft) !== editable(this.state.saved);
    }

    async load() {
        this.setState({ loading: true, error: "" });
        try {
            const board = await this.props.api.get("/api/v1/board");
            this.setState({ saved: board, draft: clone(board), loading: false });
        } catch (err) {
            this.setState({ loading: false, error: err.message });
        }
    }

    save = async () => {
        const draft = this.state.draft;
        this.setState({ saving: true });
        try {
            const body = {};
            for (const k of EDITABLE) body[k] = draft[k];
            const board = await this.props.api.put("/api/v1/board", body);
            this.setState({ saved: board, draft: clone(board), saving: false });
            this.props.toast("Board saved", "ok");
        } catch (err) {
            this.setState({ saving: false });
            this.props.toast(err.message, "err");
        }
    };

    revert = () => this.setState(s => ({ draft: clone(s.saved) }));

    /** Changes the draft through a copy: update(d => { d.title = "x"; }). */
    update(change) {
        const draft = clone(this.state.draft);
        change(draft);
        this.setState({ draft });
    }

    updateAction(id, change) {
        this.update(d => {
            const a = d.actions.find(x => x.id === id);
            if (a) change(a, d);
        });
    }

    takeId(d) {
        const max = d.actions.reduce((m, a) => Math.max(m, a.id || 0), 0);
        const id = Math.max(d.nextId || 1, max + 1);
        d.nextId = id + 1;
        return id;
    }

    addAction = e => {
        e.preventDefault();
        const add = this.state.add;
        const command = add.command.trim();
        if (!command) return;
        this.update(d => {
            d.actions.push({
                id: this.takeId(d), name: add.name.trim() || command, command,
                category: add.category.trim() || "General", iconId: Number(add.iconId) || 0,
                enabled: true, showIcon: true, showText: true,
            });
        });
        this.setState({ add: { name: "", command: "", category: add.category, iconId: "" } });
    };

    importEmotes = async () => {
        if (this.isDirty()) {
            this.props.toast("Save or revert your changes first", "err");
            return;
        }
        try {
            const r = await this.props.api.post("/api/v1/board/import-emotes");
            this.setState({ saved: r.board, draft: clone(r.board) });
            this.props.toast(r.added ? `Added ${r.added} emotes` : "Every unlocked emote is already on the board", "ok");
        } catch (err) {
            this.props.toast(err.message, "err");
        }
    };

    boardUrl() {
        return (this.props.publicUrl || this.props.server || location.origin).replace(/\/+$/, "") + "/board";
    }

    filtered(d) {
        const f = this.state.filter.trim().toLowerCase();
        return !f ? d.actions : d.actions.filter(a =>
            a.name.toLowerCase().includes(f) || a.command.toLowerCase().includes(f) || (a.category || "").toLowerCase().includes(f));
    }

    // ---------- render ----------
    render(p, s) {
        if (!s.draft) {
            return h("div", { class: "card" },
                h("div", { class: "card-head" }, h("h2", null, "Public board")),
                s.error ? h("p", { class: "form-error" }, s.error, " ", h("button", { class: "btn btn-ghost btn-sm", onClick: () => this.load() }, "Retry"))
                    : h(Empty, null, s.loading ? "Loading…" : "Not loaded."));
        }
        const d = s.draft;
        const dirty = this.isDirty();
        return h("div", { class: "card" },
            h("div", { class: "card-head" },
                h("h2", null, "Public board"),
                h("div", { class: "head-actions" },
                    h(Switch, {
                        checked: d.enabled, label: "Enabled", title: "When off, /board and its API answer 'the board is off'",
                        onChange: v => this.update(x => { x.enabled = v; }),
                    }),
                    h("a", { class: "btn btn-ghost btn-sm", href: this.boardUrl(), target: "_blank", rel: "noopener" }, "Open ↗"),
                    h("button", {
                        class: "btn btn-ghost btn-sm", title: this.boardUrl(),
                        onClick: async () => this.props.toast((await copyText(this.boardUrl())) ? "Link copied" : "Copy failed", "ok"),
                    }, "Copy link"),
                    h("button", { class: "btn btn-ghost btn-sm", title: "Reload from the plugin (drops unsaved changes)", onClick: () => this.load() }, "↻"))),
            h("p", { class: "muted small" },
                "Anyone with the link can press these buttons, without the token. Each one broadcasts its command to every client, " +
                "remote clients included. Visitors only send the button id, so nothing else can be run."),
            h("div", { class: "board-settings" },
                h("label", { class: "field" }, h("span", null, "Title"),
                    h("input", { type: "text", maxLength: 60, value: d.title, onInput: e => { const v = e.currentTarget.value; this.update(x => { x.title = v; }); } }))),
            h("div", { class: "subtabs" },
                SUBTABS.map(([id, label]) => h("button", {
                    key: id, class: "subtab" + (s.sub === id ? " active" : ""), onClick: () => this.setState({ sub: id }),
                }, label, id === "buttons" ? h("span", { class: "count" }, d.actions.length) : null))),
            s.sub === "buttons" ? this.renderButtons(d) : null,
            s.sub === "appearance" ? this.renderAppearance(d) : null,
            s.sub === "layout" ? h(LayoutBuilder, {
                layout: d.layout, actions: d.actions,
                onChange: layout => this.update(x => { x.layout = layout; }),
            }) : null,
            s.sub === "embed" ? this.renderEmbed(d) : null,
            dirty ? h("div", { class: "savebar" },
                h("span", null, "Unsaved changes"),
                h("button", { class: "btn btn-ghost btn-sm", onClick: this.revert, disabled: s.saving }, "Revert"),
                h("button", { class: "btn btn-primary btn-sm", onClick: this.save, disabled: s.saving }, s.saving ? "Saving…" : "Save")) : null);
    }

    renderButtons(d) {
        const s = this.state;
        const add = s.add;
        const rows = this.filtered(d);
        const favorites = new Set(d.favorites || []);
        const categories = [...new Set(d.actions.map(a => a.category).filter(Boolean))].sort();
        const setAdd = (k, v) => this.setState({ add: { ...add, [k]: v } });
        const setShown = enabled => this.update(x => {
            const ids = new Set(this.filtered(x).map(a => a.id));
            x.actions.forEach(a => { if (ids.has(a.id)) a.enabled = enabled; });
        });

        return h("div", null,
            h("form", { class: "board-add", onSubmit: this.addAction, autocomplete: "off" },
                h("input", { type: "text", placeholder: "Name", maxLength: 60, value: add.name, onInput: e => setAdd("name", e.currentTarget.value) }),
                h("input", { type: "text", placeholder: "/clap", spellcheck: false, value: add.command, onInput: e => setAdd("command", e.currentTarget.value) }),
                h("input", { type: "text", placeholder: "Category", list: "boardCategories", maxLength: 40, value: add.category, onInput: e => setAdd("category", e.currentTarget.value) }),
                h("input", { id: "baIcon", type: "number", min: 0, placeholder: "Icon id", value: add.iconId, onInput: e => setAdd("iconId", e.currentTarget.value) }),
                h("button", { class: "btn btn-primary btn-sm", type: "submit", disabled: !add.command.trim() }, "Add")),
            h("datalist", { id: "boardCategories" }, categories.map(c => h("option", { key: c, value: c }))),
            h("div", { class: "board-toolbar" },
                h("input", { class: "search", type: "search", placeholder: "Filter by name, command or category", value: s.filter, onInput: e => this.setState({ filter: e.currentTarget.value }) }),
                h("button", { class: "btn btn-ghost btn-sm", title: "Add this character's unlocked emotes that are not on the board", onClick: this.importEmotes }, "Import unlocked emotes"),
                h("button", { class: "btn btn-ghost btn-sm", onClick: () => setShown(true) }, "Enable shown"),
                h("button", { class: "btn btn-ghost btn-sm", onClick: () => setShown(false) }, "Disable shown")),
            d.actions.length === 0
                ? h(Empty, null, "No buttons yet: add a command above or import your unlocked emotes.")
                : h("div", { class: "table-wrap" },
                    h("table", { class: "board-table" },
                        h("thead", null, h("tr", null,
                            h("th", { class: "col-on", title: "Shown on the board" }, "On"),
                            h("th", { class: "col-on", title: "On the Favorites tab" }, "★"),
                            h("th", { class: "col-icon" }),
                            h("th", null, "Name"),
                            h("th", null, "Command"),
                            h("th", null, "Category"),
                            h("th", { class: "col-iconid" }, "Icon id"),
                            h("th", { class: "col-flags", title: "Show the icon / the name on the key" }, "Icon · Text"),
                            h("th", { class: "col-actions" }))),
                        h("tbody", null, rows.map(a => this.renderRow(a, favorites.has(a.id)))))));
    }

    renderRow(a, fav) {
        const set = (k, v) => this.updateAction(a.id, x => { x[k] = v; });
        const url = iconUrl(a.iconId);
        return h("tr", { key: a.id, class: a.enabled ? "" : "off" },
            h("td", { class: "col-on" }, h("input", { type: "checkbox", checked: a.enabled, onChange: e => set("enabled", e.currentTarget.checked) })),
            h("td", { class: "col-on" }, h("button", {
                class: "star" + (fav ? " on" : ""), title: fav ? "On the Favorites tab" : "Add to the Favorites tab",
                onClick: () => this.update(x => {
                    x.favorites = fav ? x.favorites.filter(id => id !== a.id) : [...(x.favorites || []), a.id];
                }),
            }, fav ? "★" : "☆")),
            h("td", { class: "col-icon" }, url ? h("img", { src: url, alt: "", loading: "lazy", onError: e => { e.currentTarget.style.visibility = "hidden"; } }) : null),
            h("td", null, h("input", { type: "text", maxLength: 60, value: a.name, onInput: e => set("name", e.currentTarget.value) })),
            h("td", null, h("input", { class: "cmd", type: "text", spellcheck: false, value: a.command, onInput: e => set("command", e.currentTarget.value) })),
            h("td", null, h("input", { type: "text", list: "boardCategories", maxLength: 40, value: a.category, onInput: e => set("category", e.currentTarget.value) })),
            h("td", { class: "col-iconid" }, h("input", { type: "number", min: 0, value: a.iconId || "", placeholder: "0", onInput: e => set("iconId", Math.max(0, Number(e.currentTarget.value) || 0)) })),
            h("td", { class: "col-flags" },
                h("input", { type: "checkbox", title: "Show the icon", checked: a.showIcon !== false, onChange: e => set("showIcon", e.currentTarget.checked) }),
                " ",
                h("input", { type: "checkbox", title: "Show the name", checked: a.showText !== false, onChange: e => set("showText", e.currentTarget.checked) })),
            h("td", { class: "col-actions" }, h("button", {
                class: "icon-del", title: "Delete",
                onClick: () => this.update(x => {
                    x.actions = x.actions.filter(y => y.id !== a.id);
                    x.favorites = (x.favorites || []).filter(id => id !== a.id);
                }),
            }, "✕")));
    }

    renderAppearance(d) {
        const categories = [...new Set(d.actions.map(a => a.category || "General"))].sort();
        const catCols = d.categoryColumns || {};
        return h("div", null,
            h("p", { class: "muted small" },
                "What visitors see first. Each visitor can still change columns, size and favorites on their own page " +
                "(kept in their browser, with a reset button)."),
            h("div", { class: "appearance-grid" },
                h("label", { class: "field" }, h("span", null, "Columns"), select(d.columns, COLUMN_CHOICES, v => this.update(x => { x.columns = v; }))),
                h("label", { class: "field" }, h("span", null, "Size"), select(d.density, DENSITY_CHOICES, v => this.update(x => { x.density = v; }))),
                h("label", { class: "field" }, h("span", null, "Buttons"), select(d.displayMode, DISPLAY_CHOICES, v => this.update(x => { x.displayMode = v; })))),
            h("h3", { class: "subhead" }, "Columns per category"),
            categories.length === 0 ? h(Empty, null, "No categories yet.") : h("div", { class: "catcols" },
                categories.map(c => h("label", { key: c },
                    h("span", null, c),
                    select(catCols[c] || "auto", [["auto", "Inherit"], ...COLUMN_CHOICES.slice(1)], v => this.update(x => {
                        x.categoryColumns = { ...(x.categoryColumns || {}) };
                        if (v === "auto") delete x.categoryColumns[c]; else x.categoryColumns[c] = v;
                    }))))));
    }

    renderEmbed(d) {
        const saved = this.state.saved;
        const pending = (d.embedOrigins || "") !== (saved.embedOrigins || "");
        const policy = saved.embedPolicy || "'none'";
        const url = this.boardUrl();
        const local = /^https?:\/\/(localhost|127\.0\.0\.1)(:|\/|$)/.test(url);
        const snippet = `<iframe src="${url}" title="${(d.title || "MoP Board").replace(/"/g, "")}" width="100%" height="720" style="border:0;border-radius:12px" allow="fullscreen"></iframe>`;
        return h("div", { id: "sub-embed" },
            h("p", { class: "muted small" },
                "Sites that may show the public board inside an iframe (CSP ", h("code", null, "frame-ancestors"), "). Only ",
                h("code", null, "/board"), " can be embedded: the controller and every token page refuse to load in a frame. " +
                "https only (http for localhost); a wildcard like ", h("code", null, "https://*.example.com"),
                " lets every site under that domain in, so prefer the exact address."),
            h("label", { class: "field" }, h("span", null, "Allowed sites"),
                h("textarea", {
                    rows: 3, spellcheck: false, placeholder: "https://my-site.com\nhttps://streamer.example.org",
                    value: d.embedOrigins || "", onInput: e => { const v = e.currentTarget.value; this.update(x => { x.embedOrigins = v; }); },
                })),
            h("p", { class: "small " + (policy === "'none'" ? "bad" : "good"), id: "embedPolicy" },
                pending ? "Save to apply. " : "",
                policy === "'none'" ? "No site may embed the board." : "frame-ancestors " + policy),
            h("label", { class: "field" }, h("span", null, "Snippet"),
                h("textarea", { rows: 3, readonly: true, spellcheck: false, value: snippet, onFocus: e => e.currentTarget.select() })),
            h("div", { class: "row-actions" },
                h("button", { class: "btn btn-ghost btn-sm", onClick: async () => this.props.toast((await copyText(snippet)) ? "Snippet copied" : "Copy failed", "ok") }, "Copy snippet"),
                h("span", { class: "muted small" }, local
                    ? "This is a local address: other sites can only reach the board through the tunnel. Turn the tunnel on in the plugin."
                    : "Uses the tunnel's public address.")));
    }
}

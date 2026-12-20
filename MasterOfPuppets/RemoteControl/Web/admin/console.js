// Console tab: command box (autocomplete, history, target prefixes) and quick actions.
import { Component, h } from "/vendor/preact/index.js";

import { Empty } from "/shared/ui.js";

const HISTORY_KEY = "mop_history";
const FAVS_KEY = "mop_favs";
const HISTORY_MAX = 50;
const SUGGEST_MAX = 8;

function load(key, fallback) {
    try {
        const v = JSON.parse(localStorage.getItem(key) || "null");
        return Array.isArray(v) ? v : fallback;
    } catch { return fallback; }
}

function save(key, value) {
    try { localStorage.setItem(key, JSON.stringify(value)); } catch { /* private mode */ }
}

// "mopbrc "Name" /clap" -> { prefix: 'mopbrc "Name" ', base: "/clap" }
function splitPrefix(text) {
    const m = text.match(/^\/?mopbr([cg])\s+("[^"]*"|\S+)\s+/i) || text.match(/^\/?mopbrn?\s+/i);
    return m ? { prefix: m[0], base: text.slice(m[0].length) } : { prefix: "", base: text };
}

const quote = v => '"' + String(v).replace(/"/g, "") + '"';

export class ConsolePanel extends Component {
    constructor() {
        super();
        this.state = {
            mode: "command",
            text: "",
            history: load(HISTORY_KEY, []),
            historyAt: -1,
            suggestOpen: false,
            suggestAt: 0,
            favs: load(FAVS_KEY, []),
            editing: false,
            form: null,          // { name, type, cmd, index } while adding or editing a quick action
            flash: {},           // fav index -> "sent" | "failed"
            busy: false,
        };
    }

    componentDidUpdate(prev) {
        // text sent from another tab (Commands reference)
        const incoming = this.props.incoming;
        if (incoming && incoming !== prev.incoming) {
            this.setState({ mode: "command", text: incoming.text, suggestOpen: false }, () => this.focusInput(true));
        }
    }

    focusInput(toEnd) {
        const input = this.input;
        if (!input) return;
        input.focus();
        if (toEnd) input.setSelectionRange(input.value.length, input.value.length);
    }

    // ---------- autocomplete ----------
    suggestions() {
        const s = this.state;
        if (s.mode !== "command" || !s.suggestOpen) return [];
        const base = splitPrefix(s.text).base.trimStart().toLowerCase();
        if (base.length < 2 || !base.startsWith("/")) return [];
        const commands = this.props.commands || [];
        const starts = commands.filter(c => c.insert.toLowerCase().startsWith(base) && c.insert.trim().length > base.trim().length);
        const contains = commands.filter(c => !starts.includes(c) && c.command.toLowerCase().includes(base));
        return [...starts, ...contains].slice(0, SUGGEST_MAX);
    }

    /** The command whose syntax the text is using, for the hint under the box. */
    matchedCommand() {
        const base = splitPrefix(this.state.text).base.trimStart().toLowerCase();
        if (!base.startsWith("/")) return null;
        let best = null;
        for (const c of this.props.commands || []) {
            const insert = c.insert.trim().toLowerCase();
            if (insert && (base === insert || base.startsWith(insert + " ")) && (!best || insert.length > best.insert.trim().length)) best = c;
        }
        return best;
    }

    pick(item) {
        const { prefix } = splitPrefix(this.state.text);
        this.setState({ text: prefix + item.insert, suggestOpen: false, suggestAt: 0 }, () => this.focusInput(true));
    }

    // ---------- target prefixes ----------
    setPrefix(prefix) {
        const { base } = splitPrefix(this.state.text);
        this.setState({ text: prefix + base }, () => this.focusInput(true));
    }

    activePrefix() {
        const p = splitPrefix(this.state.text).prefix.trim().toLowerCase().replace(/^\//, "");
        if (!p) return "";
        if (p.startsWith("mopbrc")) return "char";
        if (p.startsWith("mopbrg")) return "group";
        return p.startsWith("mopbrn") ? "others" : "all";
    }

    // ---------- send ----------
    submit = async () => {
        const s = this.state;
        const text = s.text.trim();
        if (!text || s.busy) return;
        this.setState({ busy: true });
        const ok = await this.props.send(s.mode, text);
        const history = [text, ...s.history.filter(t => t !== text)].slice(0, HISTORY_MAX);
        save(HISTORY_KEY, history);
        // a failed command stays in the box to be fixed
        this.setState({ busy: false, history, historyAt: -1, text: ok ? splitPrefix(text).prefix : text, suggestOpen: false });
        this.focusInput(true);
    };

    onKeyDown = e => {
        const s = this.state;
        const list = this.suggestions();
        if (list.length) {
            if (e.key === "ArrowDown" || e.key === "ArrowUp") {
                e.preventDefault();
                const step = e.key === "ArrowDown" ? 1 : -1;
                this.setState({ suggestAt: (s.suggestAt + step + list.length) % list.length });
                return;
            }
            if (e.key === "Tab") {
                e.preventDefault();
                this.pick(list[s.suggestAt] || list[0]);
                return;
            }
            if (e.key === "Escape") {
                this.setState({ suggestOpen: false });
                return;
            }
        }
        if (e.key === "Enter") {
            e.preventDefault();
            this.submit();
        } else if (e.key === "Escape") {
            this.setState({ text: "", historyAt: -1 });
        } else if ((e.key === "ArrowUp" || e.key === "ArrowDown") && s.history.length) {
            e.preventDefault();
            const at = Math.max(-1, Math.min(s.history.length - 1, s.historyAt + (e.key === "ArrowUp" ? 1 : -1)));
            this.setState({ historyAt: at, text: at < 0 ? "" : s.history[at], suggestOpen: false }, () => this.focusInput(true));
        }
    };

    // ---------- quick actions ----------
    saveFavs(favs) {
        save(FAVS_KEY, favs);
        this.setState({ favs });
    }

    async runFav(index) {
        const fav = this.state.favs[index];
        if (!fav || this.state.editing) return;
        const ok = await this.props.send(fav.type || "command", fav.cmd);
        this.setState(s => ({ flash: { ...s.flash, [index]: ok ? "sent" : "failed" } }));
        setTimeout(() => this.setState(s => {
            const flash = { ...s.flash };
            delete flash[index];
            return { flash };
        }), 600);
    }

    openForm(form) {
        this.setState({ form }, () => this.nameInput?.focus());
    }

    submitForm = e => {
        e.preventDefault();
        const form = this.state.form;
        const cmd = (form.cmd || "").trim();
        if (!cmd) return;
        const entry = { name: (form.name || "").trim() || cmd, cmd, type: form.type || "command" };
        const favs = [...this.state.favs];
        if (form.index >= 0) favs[form.index] = entry; else favs.push(entry);
        this.saveFavs(favs);
        this.setState({ form: this.state.editing ? { name: "", cmd: "", type: "command", index: -1 } : null });
        this.props.toast(form.index >= 0 ? "Quick action updated" : "Quick action added", "ok");
    };

    moveFav(index, step) {
        const favs = [...this.state.favs];
        const to = index + step;
        if (to < 0 || to >= favs.length) return;
        [favs[index], favs[to]] = [favs[to], favs[index]];
        this.saveFavs(favs);
    }

    // ---------- render ----------
    render(p, s) {
        const list = this.suggestions();
        const matched = this.matchedCommand();
        const prefix = this.activePrefix();
        const isCommand = s.mode === "command";
        return h("div", { class: "console" },
            h("div", { class: "card" },
                h("div", { class: "card-head" },
                    h("h2", null, "Send"),
                    h("div", { class: "segmented", role: "radiogroup" },
                        h("button", { class: isCommand ? "active" : "", title: "Plugin command: /mop …, mopbr, mopbrn, mopbrc, mopbrg", onClick: () => this.setState({ mode: "command" }) }, "MoP command"),
                        h("button", { class: !isCommand ? "active" : "", title: "Typed in the chat box of the client running the server, only there", onClick: () => this.setState({ mode: "chat", suggestOpen: false }) }, "Game chat"))),
                isCommand ? this.renderPrefixes(prefix) : null,
                h("div", { class: "composer" },
                    h("div", { class: "input-wrap" },
                        h("input", {
                            ref: el => { this.input = el; },
                            type: "text", autocomplete: "off", spellcheck: false, value: s.text,
                            placeholder: isCommand ? '/mop run "My macro"   ·   mopbr /clap   ·   ↑ history' : "/p hello   ·   /clap   ·   text goes to /say",
                            onInput: e => this.setState({ text: e.currentTarget.value, suggestOpen: true, suggestAt: 0, historyAt: -1 }),
                            onKeyDown: this.onKeyDown,
                            onBlur: () => setTimeout(() => this.setState({ suggestOpen: false }), 150),
                        }),
                        list.length ? h("div", { class: "suggest", role: "listbox" },
                            list.map((c, i) => h("div", {
                                key: c.command,
                                class: "suggest-item" + (i === s.suggestAt ? " active" : ""),
                                onMouseDown: e => { e.preventDefault(); this.pick(c); },
                            },
                                h("span", { class: "s-kind" }, c.group),
                                h("span", { class: "s-cmd" }, c.command),
                                c.notes ? h("span", { class: "s-note" }, c.notes.split("\n")[0]) : null))) : null),
                    h("button", {
                        class: "btn btn-icon", title: "Save as quick action",
                        onClick: () => this.openForm({ name: "", cmd: s.text.trim(), type: s.mode, index: -1 }),
                    }, "☆"),
                    h("button", { class: "btn btn-primary", disabled: s.busy || !s.text.trim(), onClick: this.submit }, s.busy ? "…" : "Send")),
                h("div", { class: "hint" },
                    matched
                        ? [h("code", null, matched.command), " ", matched.notes ? matched.notes.split("\n")[0] : ""]
                        : isCommand
                            ? "Tab completes · Enter sends · ↑/↓ history · Esc clears"
                            : "Runs only on the client hosting the server, exactly as if typed in its chat box")),
            this.renderFavs());
    }

    renderPrefixes(active) {
        const targets = this.props.targets || { characters: [], groups: [] };
        const pill = (id, label, value, title) => h("button", {
            class: "pill" + (active === id ? " active" : ""), title, onClick: () => this.setPrefix(value),
        }, label);
        return h("div", { class: "prefixes" },
            h("span", { class: "muted small" }, "Send to:"),
            pill("", "As typed", "", "/mop commands already reach every local client where they should"),
            pill("all", "All clients", "mopbr ", "mopbr: every client, this one and remote ones included"),
            pill("others", "Others", "mopbrn ", "mopbrn: every client except the one running the server"),
            targets.characters?.length ? h("select", {
                class: "pill-select" + (active === "char" ? " active" : ""), title: "mopbrc: one character",
                value: "", onChange: e => { const v = e.currentTarget.value; if (v) this.setPrefix("mopbrc " + quote(v) + " "); },
            }, h("option", { value: "" }, "Character…"), targets.characters.map(c => h("option", { key: c, value: c }, c))) : null,
            targets.groups?.length ? h("select", {
                class: "pill-select" + (active === "group" ? " active" : ""), title: "mopbrg: a character group",
                value: "", onChange: e => { const v = e.currentTarget.value; if (v) this.setPrefix("mopbrg " + quote(v) + " "); },
            }, h("option", { value: "" }, "Group…"), targets.groups.map(g => h("option", { key: g, value: g }, g))) : null);
    }

    renderFavs() {
        const s = this.state;
        const form = s.form;
        return h("div", { class: "card" },
            h("div", { class: "card-head" },
                h("h2", null, "Quick actions"),
                h("div", { class: "head-actions" },
                    !s.editing ? h("button", { class: "btn btn-ghost btn-sm", onClick: () => this.openForm({ name: "", cmd: "", type: "command", index: -1 }) }, "+ Add") : null,
                    h("button", {
                        class: "btn btn-ghost btn-sm",
                        onClick: () => this.setState({ editing: !s.editing, form: s.editing ? null : { name: "", cmd: "", type: "command", index: -1 } }),
                    }, s.editing ? "Done" : "Edit"))),
            s.favs.length === 0
                ? h(Empty, null, "No quick actions yet. Type a command and press ☆, or use + Add. They are kept in this browser.")
                : h("div", { class: "fav-grid" + (s.editing ? " editing" : "") },
                    s.favs.map((fav, i) => h("div", {
                        key: i + fav.cmd,
                        class: "fav" + (s.flash[i] ? " " + s.flash[i] : ""),
                        role: "button", tabIndex: 0, title: fav.cmd,
                        onClick: () => this.runFav(i),
                        onKeyDown: e => { if (e.key === "Enter") this.runFav(i); },
                    },
                        (fav.type || "command") === "chat" ? h("span", { class: "f-badge" }, "chat") : null,
                        h("span", { class: "f-name" }, fav.name),
                        h("span", { class: "f-cmd" }, fav.cmd),
                        h("span", { class: "f-tools", onClick: e => e.stopPropagation() },
                            h("button", { title: "Move left", onClick: () => this.moveFav(i, -1) }, "←"),
                            h("button", { title: "Move right", onClick: () => this.moveFav(i, 1) }, "→"),
                            h("button", { title: "Edit", onClick: () => this.openForm({ ...fav, index: i }) }, "✎"),
                            h("button", { class: "del", title: "Remove", onClick: () => this.saveFavs(s.favs.filter((_, j) => j !== i)) }, "✕"))))),
            form ? h("form", { class: "fav-form", onSubmit: this.submitForm, autocomplete: "off" },
                h("input", {
                    id: "favName", ref: el => { this.nameInput = el; }, type: "text", placeholder: "Name", maxLength: 40, value: form.name,
                    onInput: e => this.setState({ form: { ...form, name: e.currentTarget.value } }),
                }),
                h("select", { value: form.type, onChange: e => this.setState({ form: { ...form, type: e.currentTarget.value } }) },
                    h("option", { value: "command" }, "MoP command"),
                    h("option", { value: "chat" }, "Game chat")),
                h("input", {
                    type: "text", placeholder: "mopbr /clap", spellcheck: false, value: form.cmd,
                    onInput: e => this.setState({ form: { ...form, cmd: e.currentTarget.value } }),
                }),
                h("button", { class: "btn btn-primary btn-sm", type: "submit", disabled: !form.cmd.trim() }, form.index >= 0 ? "Save" : "Add"),
                h("button", { class: "btn btn-ghost btn-sm", type: "button", onClick: () => this.setState({ form: null }) }, "Cancel")) : null);
    }
}

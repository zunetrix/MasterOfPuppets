// MoP remote controller (token). Preact, vendored like MidiBard's: no build step.
import { Component, h, render } from "/vendor/preact/index.js";

import { createApi } from "/shared/http.js";
import { Toasts, pushToast } from "/shared/ui.js";

import { BoardEditor } from "/admin/board-editor.js";
import { ConsolePanel } from "/admin/console.js";
import { MacrosPanel } from "/admin/macros.js";
import { ReferencePanel } from "/admin/reference.js";

const TOKEN_KEY = "mop_token";
const SERVER_KEY = "mop_server";
const STATUS_MS = 5000;
const RECONNECT_MS = 4000;
const LOG_MAX = 300;

const TABS = [
    ["console", "Console"],
    ["macros", "Macros"],
    ["board", "Public board"],
    ["reference", "Commands"],
];

// #token=…&server=…&tab=… : the token is kept, then taken out of the address bar
function readHash() {
    const hash = new URLSearchParams(location.hash.slice(1));
    const token = (hash.get("token") || "").trim();
    const server = (hash.get("server") || "").trim().replace(/\/+$/, "");
    const tab = hash.get("tab") || "";
    if (token) {
        hash.delete("token");
        const rest = hash.toString();
        history.replaceState({}, document.title, location.pathname + location.search + (rest ? "#" + rest : ""));
    }
    return { token, server, tab };
}

function wsUrl(server, token) {
    return server.replace(/^http/, "ws") + "/ws" + (token ? "?token=" + encodeURIComponent(token) : "");
}

class App extends Component {
    constructor() {
        super();
        const fromHash = readHash();
        if (fromHash.token) localStorage.setItem(TOKEN_KEY, fromHash.token);
        if (fromHash.server) localStorage.setItem(SERVER_KEY, fromHash.server);

        this.state = {
            token: fromHash.token || localStorage.getItem(TOKEN_KEY) || "",
            server: fromHash.server || localStorage.getItem(SERVER_KEY) || location.origin,
            tab: TABS.some(([id]) => id === fromHash.tab) ? fromHash.tab : "console",
            showLog: false,
            wsState: "offline",          // offline | connecting | online
            status: null,
            unauthorized: false,
            connOpen: false,
            connError: "",
            macros: [],
            commands: [],
            targets: { characters: [], groups: [] },
            log: [],
            logErrorsOnly: false,
            toasts: [],
            consoleText: null,           // text pushed into the console from another tab
        };
        this.api = createApi(() => this.state.server, () => this.state.token);
        this.logSeq = 0;
    }

    componentDidMount() {
        if (!this.state.token) this.setState({ connOpen: true });
        this.refreshAll();
        this.connectWs();
        this.statusTimer = setInterval(() => this.loadStatus(), STATUS_MS);
        window.addEventListener("keydown", this.onKey);
    }

    componentWillUnmount() {
        clearInterval(this.statusTimer);
        clearTimeout(this.reconnectTimer);
        window.removeEventListener("keydown", this.onKey);
        this.closeWs();
    }

    onKey = e => {
        if (e.key === "Escape" && this.state.connOpen && this.state.token) this.setState({ connOpen: false });
    };

    // ---------- data ----------
    refreshAll() {
        this.loadStatus();
        this.loadMacros();
        this.api.get("/api/v1/commands").then(r => this.setState({ commands: r.commands || [] })).catch(() => {});
        this.api.get("/api/v1/targets").then(r => this.setState({ targets: r })).catch(() => {});
    }

    async loadStatus() {
        try {
            const status = await this.api.get("/api/v1/status");
            this.setState({ status, unauthorized: false });
        } catch (err) {
            if (err.status === 401) {
                this.setState({ unauthorized: true, status: null, connOpen: true, connError: "The token was refused. Paste the current one from the plugin." });
            } else {
                this.setState({ status: null });
            }
        }
    }

    loadMacros = async () => {
        try {
            const r = await this.api.get("/api/v1/macros");
            this.setState({ macros: r.macros || [] });
        } catch (err) {
            if (err.status !== 401) this.toast(err.message, "err");
        }
    };

    // ---------- log / toasts ----------
    log = (kind, text) => {
        const entry = { id: ++this.logSeq, ts: new Date().toLocaleTimeString(), kind, text };
        this.setState(s => ({ log: [...s.log.slice(-(LOG_MAX - 1)), entry] }));
    };

    toast = (message, kind) => pushToast(this, message, kind);

    // ---------- actions ----------
    /** Runs a MoP command (dispatcher) or types into the server client's chat. True when it went through. */
    send = async (type, text) => {
        const cmd = (text || "").trim();
        if (!cmd) return false;
        this.log("sent", (type === "chat" ? "chat › " : "› ") + cmd);
        try {
            if (type === "chat") await this.api.post("/api/v1/chat", { message: cmd });
            else await this.api.post("/api/v1/command", { cmd });
            this.log("ok", "✓ " + cmd);
            return true;
        } catch (err) {
            this.log("err", "✗ " + cmd + " — " + err.message);
            this.toast(err.message, "err");
            return false;
        }
    };

    runMacro = async (name, vars) => {
        this.log("sent", "▶ " + name + (vars ? " " + vars : ""));
        try {
            await this.api.post("/api/v1/macro/run", { macro: name, vars: vars || undefined });
            this.log("ok", "✓ macro " + name);
            this.toast("▶ " + name, "ok");
            setTimeout(() => this.loadStatus(), 400);
            return true;
        } catch (err) {
            this.log("err", "✗ macro " + name + " — " + err.message);
            this.toast(err.message, "err");
            return false;
        }
    };

    stopAll = async () => {
        try {
            await this.api.post("/api/v1/stop");
            this.log("ok", "■ stop sent to every client");
            this.toast("Stopped", "ok");
            setTimeout(() => this.loadStatus(), 300);
        } catch (err) {
            this.toast(err.message, "err");
        }
    };

    useInConsole = text => this.setState({ tab: "console", consoleText: { text, at: Date.now() } });

    // ---------- WebSocket: live events (pluginCommand forwarded to remote clients) ----------
    connectWs() {
        this.closeWs();
        if (!this.state.token) return;
        this.setState({ wsState: "connecting" });
        let ws;
        try {
            ws = new WebSocket(wsUrl(this.state.server, this.state.token));
        } catch (err) {
            this.setState({ wsState: "offline" });
            this.scheduleReconnect();
            return;
        }
        this.ws = ws;
        ws.onopen = () => {
            this.setState({ wsState: "online" });
            this.loadStatus();
        };
        ws.onmessage = e => {
            let msg;
            try { msg = JSON.parse(e.data); } catch { return; }
            if (msg.type === "pluginCommand") this.log("remote", "⇄ remote clients › " + msg.payload);
            else if (msg.name === "error") this.log("err", "✗ " + (msg.data?.error || "error"));
        };
        ws.onclose = () => {
            if (this.ws !== ws) return;
            this.setState({ wsState: "offline" });
            this.scheduleReconnect();
        };
        ws.onerror = () => ws.close();
    }

    closeWs() {
        const ws = this.ws;
        this.ws = null;
        if (ws) { ws.onclose = null; ws.close(); }
    }

    scheduleReconnect() {
        clearTimeout(this.reconnectTimer);
        this.reconnectTimer = setTimeout(() => this.connectWs(), RECONNECT_MS);
    }

    // ---------- connection dialog ----------
    connect = async (server, token) => {
        server = (server || location.origin).trim().replace(/\/+$/, "");
        token = (token || "").trim();
        this.setState({ connError: "" });
        try {
            const probe = createApi(() => server, () => token);
            await probe.get("/api/v1/status");
        } catch (err) {
            this.setState({ connError: err.message });
            return;
        }
        localStorage.setItem(TOKEN_KEY, token);
        localStorage.setItem(SERVER_KEY, server);
        this.setState({ server, token, connOpen: false, unauthorized: false }, () => {
            this.refreshAll();
            this.connectWs();
            this.log("info", "Connected to " + server);
        });
    };

    forget = () => {
        localStorage.removeItem(TOKEN_KEY);
        localStorage.removeItem(SERVER_KEY);
        this.closeWs();
        this.setState({ token: "", server: location.origin, status: null, wsState: "offline", connError: "" });
    };

    // ---------- render ----------
    render(_, s) {
        const online = s.wsState === "online" && !s.unauthorized;
        const status = s.status;
        return h("div", { class: "shell" },
            this.renderTopbar(online, status),
            h("nav", { class: "tabs" },
                TABS.map(([id, label]) => h("button", {
                    key: id,
                    class: "tab" + (s.tab === id && !s.showLog ? " active" : ""),
                    onClick: () => this.setState({ tab: id, showLog: false }),
                }, label, id === "macros" && s.macros.length ? h("span", { class: "count" }, s.macros.length) : null)),
                h("button", { class: "tab tab-log" + (s.showLog ? " active" : ""), onClick: () => this.setState({ showLog: true }) }, "Log")),
            h("div", { class: "layout" + (s.showLog ? " show-log" : "") },
                h("main", { class: "panels" },
                    h("section", { class: "panel" + (s.tab === "console" ? " active" : "") },
                        h(ConsolePanel, {
                            commands: s.commands, targets: s.targets, send: this.send, toast: this.toast, incoming: s.consoleText,
                        })),
                    h("section", { class: "panel" + (s.tab === "macros" ? " active" : "") },
                        h(MacrosPanel, {
                            macros: s.macros, current: status?.currentMacro, active: s.tab === "macros",
                            run: this.runMacro, reload: this.loadMacros,
                        })),
                    h("section", { class: "panel" + (s.tab === "board" ? " active" : "") },
                        h(BoardEditor, {
                            api: this.api, toast: this.toast, active: s.tab === "board", token: s.token,
                            publicUrl: status?.publicUrl, server: s.server,
                        })),
                    h("section", { class: "panel" + (s.tab === "reference" ? " active" : "") },
                        h(ReferencePanel, { commands: s.commands, pick: this.useInConsole }))),
                this.renderLog()),
            s.connOpen ? h(ConnectDialog, {
                server: s.server, token: s.token, error: s.connError,
                canCancel: !!s.token && !s.unauthorized,
                onConnect: this.connect, onForget: this.forget, onCancel: () => this.setState({ connOpen: false }),
            }) : null,
            h(Toasts, { toasts: s.toasts }));
    }

    renderTopbar(online, status) {
        const s = this.state;
        const pillClass = s.unauthorized ? "offline" : s.wsState;
        const pillText = s.unauthorized ? "Token refused" : online ? "Connected" : s.wsState === "connecting" ? "Connecting…" : "Offline";
        const who = status ? (status.characterName || (status.isLoggedIn ? "Logged in" : "Not logged in")) : "—";
        return h("header", { class: "topbar" },
            h("div", { class: "brand" },
                h("span", { class: "brand-icon" }, "✦"),
                h("span", { class: "brand-name" }, "Master of Puppets"),
                h("span", { class: "brand-sub" }, "Remote")),
            h("div", { class: "status-chips" },
                h("span", { class: "chip", title: "Character on the client running the server" }, who),
                status?.macroRunning ? h("span", { class: "chip chip-run", title: "Macro running" },
                    h("i", { class: "pulse-dot" }), status.currentMacro || "Macro") : null,
                status ? h("span", { class: "chip", id: "clientsChip", title: "Browsers and remote clients connected to this server" },
                    status.connectedClients + " connected") : null),
            h("div", { class: "topbar-actions" },
                h("button", { class: "btn btn-danger btn-sm", title: "Stop macros and movement on every client, remote ones included", onClick: this.stopAll }, "■ Stop all"),
                h("a", { class: "btn btn-ghost btn-sm", href: s.server + "/board", target: "_blank", rel: "noopener", title: "Open the public board" }, "Board ↗"),
                h("a", { class: "btn btn-ghost btn-sm", href: s.server + "/api/docs", target: "_blank", rel: "noopener", title: "REST and WebSocket reference" }, "API"),
                h("button", { class: "status-pill " + pillClass, title: "Connection: " + s.server, onClick: () => this.setState({ connOpen: true }) },
                    h("i", null), h("span", null, pillText))));
    }

    renderLog() {
        const s = this.state;
        return h("aside", { class: "log-panel" },
            h("div", { class: "log-head" },
                h("h2", null, "Activity"),
                h("label", { class: "small muted" },
                    h("input", { type: "checkbox", checked: s.logErrorsOnly, onChange: e => this.setState({ logErrorsOnly: e.currentTarget.checked }) }),
                    " errors only"),
                h("button", { class: "btn btn-ghost btn-sm", onClick: () => this.setState({ log: [] }) }, "Clear")),
            h(LogList, { entries: s.log, errorsOnly: s.logErrorsOnly }));
    }
}

/** Keeps itself scrolled to the newest entry unless the user scrolled up. */
class LogList extends Component {
    componentDidUpdate() {
        if (this.el && this.stick) this.el.scrollTop = this.el.scrollHeight;
    }

    onScroll = () => {
        const el = this.el;
        this.stick = el.scrollHeight - el.scrollTop - el.clientHeight < 30;
    };

    render({ entries, errorsOnly }) {
        if (this.stick === undefined) this.stick = true;
        return h("div", { class: "event-log" + (errorsOnly ? " errors-only" : ""), ref: el => { this.el = el; }, onScroll: this.onScroll },
            entries.length === 0 ? h("div", { class: "log info" }, h("span", { class: "ts" }, ""), h("span", { class: "msg" }, "Commands you send and what is forwarded to remote clients show up here.")) : null,
            entries.map(e => h("div", { key: e.id, class: "log " + e.kind },
                h("span", { class: "ts" }, e.ts),
                h("span", { class: "msg" }, e.text))));
    }
}

class ConnectDialog extends Component {
    constructor(props) {
        super(props);
        this.state = { server: props.server, token: props.token, busy: false };
    }

    submit = async e => {
        e.preventDefault();
        this.setState({ busy: true });
        await this.props.onConnect(this.state.server, this.state.token);
        this.setState({ busy: false });
    };

    render(p, s) {
        return h("div", { class: "modal-backdrop" },
            h("form", { class: "modal", onSubmit: this.submit, autocomplete: "off" },
                h("h2", null, "Connect"),
                h("p", { class: "muted small" },
                    "The token is in the plugin: Settings → Remote Control → API Token. Links copied from there already carry it."),
                h("label", { class: "field" }, h("span", null, "Server"),
                    h("input", { type: "url", value: s.server, placeholder: location.origin, onInput: e => this.setState({ server: e.currentTarget.value }) })),
                h("label", { class: "field" }, h("span", null, "Token"),
                    h("input", { type: "password", value: s.token, spellcheck: false, autofocus: true, onInput: e => this.setState({ token: e.currentTarget.value }) })),
                p.error ? h("p", { class: "form-error" }, p.error) : null,
                h("div", { class: "dialog-actions" },
                    h("button", { type: "button", class: "btn btn-ghost", id: "connForget", onClick: p.onForget, title: "Remove the saved token from this browser" }, "Forget"),
                    p.canCancel ? h("button", { type: "button", class: "btn btn-ghost", onClick: p.onCancel }, "Cancel") : null,
                    h("button", { type: "submit", class: "btn btn-primary", disabled: s.busy }, s.busy ? "Connecting…" : "Connect"))));
    }
}

render(h(App), document.getElementById("app"));

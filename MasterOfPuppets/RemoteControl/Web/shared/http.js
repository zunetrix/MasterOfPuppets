/**
 * JSON requests. Errors carry `status` and `code` from the server's { code, message } body;
 * a failed command result ({ ok: false, error }) is thrown the same way.
 */
export async function requestJson(url, options = {}) {
    const headers = new Headers(options.headers || {});
    if (options.token) headers.set("Authorization", "Bearer " + options.token);
    if (options.body !== undefined && !headers.has("Content-Type")) headers.set("Content-Type", "application/json");

    let response;
    try {
        response = await fetch(url, {
            method: options.method || "GET",
            body: options.body === undefined ? undefined : JSON.stringify(options.body),
            headers,
            cache: "no-store",
            signal: options.signal,
        });
    } catch (cause) {
        if (cause?.name === "AbortError") throw cause;
        const error = new Error("Cannot reach the plugin: is the game running with Remote Control on?");
        error.code = "network_unreachable";
        throw error;
    }

    if (response.status === 204) return null;

    let body = null;
    if ((response.headers.get("content-type") || "").includes("application/json")) {
        try { body = await response.json(); } catch { body = null; }
    }

    if (!response.ok || body == null || body.ok === false) {
        const error = new Error(
            body?.message || body?.error ||
            (response.status === 401 ? "Wrong or missing token." : "Request failed (HTTP " + response.status + ")."));
        error.status = response.status;
        error.code = body?.code || (response.status === 401 ? "unauthorized" : undefined);
        throw error;
    }
    return body;
}

/** Requests against one server with one token: api.get("/api/v1/status"), api.post(path, body), api.put(path, body). */
export function createApi(getServer, getToken) {
    const call = (method, path, body) => requestJson(getServer() + path, { method, body, token: getToken() });
    return {
        get: path => call("GET", path),
        post: (path, body) => call("POST", path, body ?? {}),
        put: (path, body) => call("PUT", path, body ?? {}),
    };
}

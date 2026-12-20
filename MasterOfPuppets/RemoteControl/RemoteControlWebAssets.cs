namespace MasterOfPuppets.RemoteControl;

/// <summary>
/// Maps request paths to the web UI embedded under <c>RemoteControl/Web/</c>. Pages are Preact ES modules
/// (vendored, no build step), like MidiBard's.
/// </summary>
internal static class RemoteControlWebAssets {
    private static readonly EmbeddedWebAssets Assets = new(typeof(RemoteControlWebAssets).Assembly, "RemoteControl.Web.");

    public static bool TryGet(string urlPath, out WebAsset asset) {
        asset = null!;
        return TryGetRelativePath(urlPath, out var relativePath) && Assets.TryGet(relativePath, out asset);
    }

    private static bool TryGetRelativePath(string urlPath, out string relativePath) {
        relativePath = urlPath switch {
            "/" or "/index.html" => "index.html",
            "/app.js" => "app.js",
            "/styles.css" => "styles.css",
            "/api/docs" => "docs.html",
            // public board: no token (its API only runs the actions the admin published)
            "/board" or "/board/" => "board.html",
            "/board/board.js" => "board.js",
            "/board/board.css" => "board.css",
            "/licenses/preact.txt" => "vendor/preact/LICENSE.txt",
            _ => string.Empty,
        };

        if (relativePath.Length > 0)
            return true;

        return EmbeddedWebAssets.TryMapPrefix(urlPath, "/vendor/preact/", out relativePath) ||
            EmbeddedWebAssets.TryMapPrefix(urlPath, "/shared/", out relativePath) ||
            EmbeddedWebAssets.TryMapPrefix(urlPath, "/admin/", out relativePath);
    }
}

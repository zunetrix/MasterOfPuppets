using ZuneCommon.Web;

namespace MasterOfPuppets.RemoteControl;

/// <summary>
/// Maps request paths to the web UI embedded under <c>RemoteControl/Web/</c>.
/// </summary>
internal static class RemoteControlWebAssets {
    private static readonly EmbeddedWebAssets Assets = new(typeof(RemoteControlWebAssets).Assembly, "RemoteControl.Web.");

    public static bool TryGet(string urlPath, out WebAsset asset) {
        asset = null!;
        var relativePath = urlPath switch {
            "/" or "/index.html" => "index.html",
            "/app.js" => "app.js",
            "/styles.css" => "styles.css",
            "/api/docs" => "docs.html",
            _ => null,
        };

        return relativePath != null && Assets.TryGet(relativePath, out asset);
    }
}

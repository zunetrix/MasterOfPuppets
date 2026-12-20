using System.Text;
using System.Text.RegularExpressions;

using MasterOfPuppets.RemoteControl;

using Xunit;

namespace MasterOfPuppetsTests;

public class RemoteControlWebAssetsTests {
    [Theory]
    [InlineData("/", "text/html")]
    [InlineData("/index.html", "text/html")]
    [InlineData("/app.js", "text/javascript")]
    [InlineData("/styles.css", "text/css")]
    [InlineData("/api/docs", "text/html")]
    [InlineData("/board", "text/html")]
    [InlineData("/board/", "text/html")]
    [InlineData("/board/board.js", "text/javascript")]
    [InlineData("/board/board.css", "text/css")]
    [InlineData("/vendor/preact/index.js", "text/javascript")]
    [InlineData("/licenses/preact.txt", "text/plain")]
    [InlineData("/shared/http.js", "text/javascript")]
    [InlineData("/shared/ui.js", "text/javascript")]
    [InlineData("/shared/icons.js", "text/javascript")]
    [InlineData("/admin/console.js", "text/javascript")]
    [InlineData("/admin/macros.js", "text/javascript")]
    [InlineData("/admin/reference.js", "text/javascript")]
    [InlineData("/admin/board-editor.js", "text/javascript")]
    [InlineData("/admin/layout-builder.js", "text/javascript")]
    public void EmbeddedPagesAreServed(string path, string mediaType) {
        Assert.True(RemoteControlWebAssets.TryGet(path, out var asset));
        Assert.StartsWith(mediaType, asset.ContentType);
        Assert.NotEmpty(asset.Content);
    }

    [Theory]
    [InlineData("/missing.js")]
    [InlineData("/../MasterOfPuppets.dll")]
    [InlineData("/vendor/preact/../app.js")]
    [InlineData("/vendor/preact/")]
    [InlineData("/admin/")]
    [InlineData("/api/v1/status")]
    public void OtherPathsAreNotAssets(string path) {
        Assert.False(RemoteControlWebAssets.TryGet(path, out _));
    }

    // every absolute module import in a served script must itself be served, or the page dies on load
    [Theory]
    [InlineData("/app.js")]
    [InlineData("/admin/console.js")]
    [InlineData("/admin/macros.js")]
    [InlineData("/admin/reference.js")]
    [InlineData("/admin/board-editor.js")]
    [InlineData("/admin/layout-builder.js")]
    [InlineData("/shared/ui.js")]
    public void ModuleImportsResolve(string path) {
        Assert.True(RemoteControlWebAssets.TryGet(path, out var asset));
        var script = Encoding.UTF8.GetString(asset.Content);
        var imports = Regex.Matches(script, "from \"(/[^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
        Assert.NotEmpty(imports);
        foreach (var import in imports)
            Assert.True(RemoteControlWebAssets.TryGet(import, out _), $"{path} imports {import}, which is not served");
    }

    // the CSP allows only same-origin scripts and styles (icons come from XIVAPI)
    [Theory]
    [InlineData("/")]
    [InlineData("/board")]
    public void PagesLoadOnlyEmbeddedScriptsAndStyles(string path) {
        Assert.True(RemoteControlWebAssets.TryGet(path, out var asset));
        var html = Encoding.UTF8.GetString(asset.Content);
        Assert.DoesNotContain("https://", html);
        Assert.DoesNotContain("http://", html);
        Assert.DoesNotContain("<script>", html);
    }
}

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
    public void EmbeddedPagesAreServed(string path, string mediaType) {
        Assert.True(RemoteControlWebAssets.TryGet(path, out var asset));
        Assert.StartsWith(mediaType, asset.ContentType);
        Assert.NotEmpty(asset.Content);
    }

    [Theory]
    [InlineData("/missing.js")]
    [InlineData("/../MasterOfPuppets.dll")]
    [InlineData("/api/v1/status")]
    public void OtherPathsAreNotAssets(string path) {
        Assert.False(RemoteControlWebAssets.TryGet(path, out _));
    }
}

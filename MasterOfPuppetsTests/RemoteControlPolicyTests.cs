using MasterOfPuppets.RemoteControl;

using Xunit;

namespace MasterOfPuppetsTests;

public class FrameAncestorsPolicyTests {
    [Theory]
    [InlineData("https://my-site.app", "https://my-site.app")]
    [InlineData("https://my-site.app/", "https://my-site.app")]
    [InlineData("https://my-site.app/path/page", "https://my-site.app")]
    [InlineData("https://MY-SITE.app:8443", "https://my-site.app:8443")]
    [InlineData("https://*.example.com", "https://*.example.com")]
    [InlineData("http://localhost:3000", "http://localhost:3000")]
    [InlineData("http://127.0.0.1", "http://127.0.0.1")]
    public void AcceptsAndNormalizesOrigins(string entry, string expected) {
        Assert.True(FrameAncestorsPolicy.TryNormalizeOrigin(entry, out var origin));
        Assert.Equal(expected, origin);
    }

    [Theory]
    [InlineData("http://my-site.app")]          // http only for localhost
    [InlineData("http://*.localhost")]
    [InlineData("https://*.com")]               // a whole TLD
    [InlineData("my-site.app")]                 // no scheme
    [InlineData("https://my-site.app?x=1")]
    [InlineData("https://user@my-site.app")]
    [InlineData("https://my-site.app'; script-src *")]
    [InlineData("'self'")]
    [InlineData("*")]
    public void RejectsUnsafeEntries(string entry) {
        Assert.False(FrameAncestorsPolicy.TryNormalizeOrigin(entry, out _));
    }

    [Fact]
    public void BuildsTheDirectiveFromAFreeFormList() {
        Assert.Equal("https://a.app https://b.app",
            FrameAncestorsPolicy.Build("https://a.app, https://b.app\nhttps://a.app ; bad-entry"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nothing valid here")]
    public void NothingValidMeansNone(string? input) {
        Assert.Equal(FrameAncestorsPolicy.None, FrameAncestorsPolicy.Build(input));
    }
}

public class RemoteCommandSplitTests {
    [Theory]
    [InlineData("\"Group A\" /clap motion", "Group A", "/clap motion")]
    [InlineData("Healers /mop formation \"My formation\"", "Healers", "/mop formation \"My formation\"")]
    [InlineData("  \"Name\"   /wave", "Name", "/wave")]
    [InlineData("/clap", "/clap", "")]
    [InlineData("", "", "")]
    public void SplitsTheFirstArgumentAndKeepsTheRestAsWritten(string text, string first, string rest) {
        var (f, r) = RemoteCommandDispatcher.SplitFirst(text);
        Assert.Equal(first, f);
        Assert.Equal(rest, r);
    }

    [Fact]
    public void ForwardedCommandsRoundTripThroughTheSplit() {
        var payload = RemoteCommandDispatcher.BroadcastGroup("Group \"A\"", "/mop formation \"Circle\"");
        Assert.Equal("mopbrg \"Group A\" /mop formation \"Circle\"", payload);

        var (_, afterVerb) = RemoteCommandDispatcher.SplitFirst(payload);
        var (group, command) = RemoteCommandDispatcher.SplitFirst(afterVerb);
        Assert.Equal("Group A", group);
        Assert.Equal("/mop formation \"Circle\"", command);
    }
}

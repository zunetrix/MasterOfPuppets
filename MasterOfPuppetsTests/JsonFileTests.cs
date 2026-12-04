using System;
using System.Collections.Generic;
using System.IO;

using Xunit;

using ZuneCommon.Util;

namespace MasterOfPuppetsTests;

public class JsonFileTests : IDisposable {
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ZuneCommon.JsonFileTests", Guid.NewGuid().ToString("N"));

    public void Dispose() {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    private sealed class Sample {
        public string Name { get; set; } = string.Empty;
        public List<int> Values { get; set; } = new();
    }

    [Fact]
    public void Save_CreatesMissingFolders_AndLoadRoundTrips() {
        var path = Path.Combine(_dir, "nested", "sample.json");

        JsonFile.Save(path, new Sample { Name = "a", Values = { 1, 2 } });
        var loaded = JsonFile.Load<Sample>(path);

        Assert.NotNull(loaded);
        Assert.Equal("a", loaded.Name);
        Assert.Equal([1, 2], loaded.Values);
    }

    [Fact]
    public void Save_Overwrites_AndLeavesNoTemporaryFiles() {
        var path = Path.Combine(_dir, "sample.json");

        JsonFile.Save(path, new Sample { Name = "first" });
        JsonFile.Save(path, new Sample { Name = "second" });

        Assert.Equal("second", JsonFile.Load<Sample>(path)!.Name);
        Assert.Equal([path], Directory.GetFiles(_dir));
    }

    [Fact]
    public void Save_WritesUtf8WithoutBom() {
        var path = Path.Combine(_dir, "sample.json");

        JsonFile.Save(path, new Sample { Name = "ção" });

        var bytes = File.ReadAllBytes(path);
        Assert.False(bytes is [0xEF, 0xBB, 0xBF, ..]);
        Assert.Equal("ção", JsonFile.Load<Sample>(path)!.Name);
    }

    [Fact]
    public void Load_MissingFile_ReturnsDefault() {
        Assert.Null(JsonFile.Load<Sample>(Path.Combine(_dir, "missing.json")));
    }

    [Fact]
    public void ReadAllTextShared_WhileAnotherHandleWrites_Succeeds() {
        var path = Path.Combine(_dir, "shared.json");
        JsonFile.Save(path, new Sample { Name = "x" });

        using var writer = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        Assert.Contains("\"x\"", JsonFile.ReadAllTextShared(path));
    }
}

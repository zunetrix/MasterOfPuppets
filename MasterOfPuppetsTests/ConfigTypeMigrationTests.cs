using System.Collections.Generic;

using Newtonsoft.Json;

using Xunit;

using ZuneCommon.Ui;

namespace MasterOfPuppetsTests;

/// <summary>
/// UiTheme moved from the MasterOfPuppets assembly to ZuneCommon, but configs saved by older versions still name
/// the old type in "$type". These tests use the same Newtonsoft settings as Dalamud's
/// PluginConfigurations (LoadForType for reading, SerializeConfig for writing).
/// </summary>
public class ConfigTypeMigrationTests {
    private class ConfigStandIn {
        public string SelectedThemeId { get; set; } = string.Empty;
        public List<UiTheme> CustomThemes { get; set; } = new();
    }

    private const string LegacyConfigJson = """
        {
          "$type": "MasterOfPuppets.Configuration, MasterOfPuppets",
          "SelectedThemeId": "my-theme",
          "CustomThemes": {
            "$type": "System.Collections.Generic.List`1[[MasterOfPuppets.UiTheme, MasterOfPuppets]], System.Private.CoreLib",
            "$values": [
              {
                "$type": "MasterOfPuppets.UiTheme, MasterOfPuppets",
                "Id": "my-theme",
                "Name": "My Theme"
              }
            ]
          }
        }
        """;

    // PluginConfigurations.LoadForType: no TypeNameHandling, so "$type" is ignored and the declared types are used
    [Fact]
    public void LegacyTypeNames_LoadWithDalamudLoadForTypeSettings() {
        var config = JsonConvert.DeserializeObject<ConfigStandIn>(LegacyConfigJson, new JsonSerializerSettings());

        Assert.NotNull(config);
        Assert.Equal("my-theme", config.SelectedThemeId);
        var theme = Assert.Single(config.CustomThemes);
        Assert.Equal("my-theme", theme.Id);
        Assert.Equal("My Theme", theme.Name);
    }

    // PluginConfigurations.SerializeConfig writes the new assembly-qualified name, which loads back the same way
    [Fact]
    public void SavedConfig_RoundTripsWithDalamudSettings() {
        var saved = JsonConvert.SerializeObject(
            new ConfigStandIn { SelectedThemeId = "x", CustomThemes = { new UiTheme { Id = "x", Name = "X" } } },
            new JsonSerializerSettings {
                TypeNameAssemblyFormatHandling = TypeNameAssemblyFormatHandling.Simple,
                TypeNameHandling = TypeNameHandling.Objects,
            });

        Assert.Contains("ZuneCommon.Ui.UiTheme, ZuneCommon", saved);

        var loaded = JsonConvert.DeserializeObject<ConfigStandIn>(saved, new JsonSerializerSettings());
        Assert.Equal("X", Assert.Single(loaded!.CustomThemes).Name);
    }

    private class StoreConfigStandIn : IThemeStore, IDetachedPageStore {
        public string SelectedThemeId { get; set; } = string.Empty;
        public List<UiTheme> CustomThemes { get; set; } = new();
        public List<string> DetachedPages { get; set; } = new();
        IReadOnlyList<UiTheme> IThemeStore.CustomThemes => CustomThemes;
        ICollection<string> IDetachedPageStore.DetachedPages => DetachedPages;
        public void Save() { }
    }

    // "$type" always names the runtime class; interfaces it implements are not written,
    // and explicit interface members are not serialized
    [Fact]
    public void ConfigImplementingInterfaces_RoundTripsWithDalamudSettings() {
        var saved = JsonConvert.SerializeObject(
            new StoreConfigStandIn { SelectedThemeId = "x", DetachedPages = { "main/Macros" } },
            DalamudSaveSettings);

        Assert.Contains("StoreConfigStandIn", saved);
        Assert.DoesNotContain("IThemeStore", saved);
        Assert.DoesNotContain("IDetachedPageStore", saved);

        var loaded = JsonConvert.DeserializeObject<StoreConfigStandIn>(saved, new JsonSerializerSettings());
        Assert.Equal("x", loaded!.SelectedThemeId);
        Assert.Equal("main/Macros", Assert.Single(loaded.DetachedPages));
    }

    private class BaseEntry {
        public string Name { get; set; } = string.Empty;
    }

    private class DerivedEntry : BaseEntry {
        public int Extra { get; set; }
    }

    private class PolymorphicConfigStandIn {
        public List<BaseEntry> Entries { get; set; } = new();
    }

    // The real limit of Dalamud's loader: "$type" is ignored on load, so a property declared as a base class
    // gets the base class back (derived data is lost); an interface or abstract type would fail to load.
    // Config properties must be declared with the concrete type they hold.
    [Fact]
    public void PolymorphicProperty_LoadsAsDeclaredTypeWithDalamudSettings() {
        var saved = JsonConvert.SerializeObject(
            new PolymorphicConfigStandIn { Entries = { new DerivedEntry { Name = "a", Extra = 5 } } },
            DalamudSaveSettings);

        Assert.Contains("DerivedEntry", saved);

        var loaded = JsonConvert.DeserializeObject<PolymorphicConfigStandIn>(saved, new JsonSerializerSettings());
        var entry = Assert.Single(loaded!.Entries);
        Assert.IsNotType<DerivedEntry>(entry);
        Assert.Equal("a", entry.Name);
    }

    private static readonly JsonSerializerSettings DalamudSaveSettings = new() {
        TypeNameAssemblyFormatHandling = TypeNameAssemblyFormatHandling.Simple,
        TypeNameHandling = TypeNameHandling.Objects,
    };

    // Why it matters: code that reads a config WITH type handling breaks on the old type names
    [Fact]
    public void LegacyTypeNames_FailWithTypeNameHandling() {
        Assert.Throws<JsonSerializationException>(() =>
            JsonConvert.DeserializeObject<ConfigStandIn>(LegacyConfigJson, new JsonSerializerSettings {
                TypeNameHandling = TypeNameHandling.Objects,
            }));
    }
}

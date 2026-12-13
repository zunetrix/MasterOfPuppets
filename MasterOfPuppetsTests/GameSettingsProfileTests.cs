using System.Linq;

using MasterOfPuppets;

using Xunit;

public class GameSettingsProfileTests {
    [Theory]
    [InlineData("ShadowVisibilityTypeParty_DX11", GameSettingsCategory.Shadows)]
    [InlineData("SSAO_DX11", GameSettingsCategory.Graphics)]
    [InlineData("GraphicsRezoScale", GameSettingsCategory.Display)]
    [InlineData("Fps", GameSettingsCategory.Performance)]
    [InlineData("FPSDownAFK", GameSettingsCategory.Performance)]
    [InlineData("DisplayObjectLimitType2", GameSettingsCategory.Performance)]
    [InlineData("FPSCameraInterpolationType", GameSettingsCategory.Camera)]
    [InlineData("IdlingCameraSwitchType", GameSettingsCategory.Camera)]
    [InlineData("SoundMaster", GameSettingsCategory.Sound)]
    [InlineData("IsSndBgm", GameSettingsCategory.Sound)]
    [InlineData("PadMode", GameSettingsCategory.Input)]
    [InlineData("HotbarLock", GameSettingsCategory.Hotbars)]
    [InlineData("NamePlateDispTypeParty", GameSettingsCategory.Nameplates)]
    [InlineData("LogChatBubbleShowMax", GameSettingsCategory.ChatLog)]
    [InlineData("ColorThemeType", GameSettingsCategory.Display)]
    [InlineData("AutoLockOn", GameSettingsCategory.Targeting)]
    [InlineData("BahamutSize", GameSettingsCategory.Character)]
    public void Classify_Known_Keys(string key, GameSettingsCategory expected) =>
        Assert.Equal(expected, GameSettingsCategories.Classify(key));

    [Fact]
    public void Classify_Unknown_Key_Uses_Source() {
        Assert.Equal(GameSettingsCategory.Interface, GameSettingsCategories.Classify("Gil", GameSettingsSource.Ui));
        Assert.Equal(GameSettingsCategory.Other, GameSettingsCategories.Classify("Gil", GameSettingsSource.System));
        Assert.Equal(GameSettingsCategory.Other, GameSettingsCategories.Classify("Gil"));
    }

    [Fact]
    public void Every_Default_Key_Has_A_Specific_Category() {
        var unclassified = GameSettingsManager.DefaultGameSettingsProfileKeys
            .Where(k => GameSettingsCategories.Classify(k, GameSettingsSource.System) == GameSettingsCategory.Other)
            .ToList();
        // the clock options and the fellowship notice have no better place than Other / Interface
        Assert.All(unclassified, k => Assert.True(k.StartsWith("Time") || k == "FellowshipShowNewNotice", k));
    }

    [Fact]
    public void Location_Follows_The_Source() {
        Assert.Equal("System Configuration > Graphics Settings",
            GameSettingsCategories.Location(GameSettingsCategory.Shadows, GameSettingsSource.System));
        Assert.Equal("Character Configuration > Control Settings",
            GameSettingsCategories.Location(GameSettingsCategory.Camera, GameSettingsSource.UiControl));
        Assert.Equal("Character Configuration > Hotbar Settings",
            GameSettingsCategories.Location(GameSettingsCategory.Hotbars, null));
    }

    [Fact]
    public void Profile_Values_Formats_Every_Type() {
        var profile = new GameSettingsProfile();
        profile.System.UIntSettings["Fps"] = 2;
        profile.System.FloatSettings["Gamma"] = 0.5f;
        profile.UiControl.StringSettings["LogTabName2"] = "Tab";

        var values = profile.Values();

        Assert.Equal((GameSettingsSource.System, "2"), values["fps"]);
        Assert.Equal((GameSettingsSource.System, "0.5"), values["Gamma"]);
        Assert.Equal((GameSettingsSource.UiControl, "Tab"), values["LogTabName2"]);
    }

    [Theory]
    [InlineData("/mop settingsprofile \"low graphics\"", "low graphics", false)]
    [InlineData("  /MOP SettingsProfile low", "low", false)]
    [InlineData("# /mop settingsprofile \"normal-graphics\"", "normal-graphics", true)]
    [InlineData("/mop settingsprofile \"say \\\"hi\\\"\"", "say \"hi\"", false)]
    public void TryParse_Reads_Settings_Profile_Lines(string line, string name, bool commented) {
        Assert.True(LoginMacroProfiles.TryParse(line, out var parsed, out var isCommented));
        Assert.Equal(name, parsed);
        Assert.Equal(commented, isCommented);
    }

    [Theory]
    [InlineData("/mop sound on")]
    [InlineData("# 1. Create a Game Settings Profile named \"x\"")]
    [InlineData("/mop settingsprofiles x")]
    public void TryParse_Ignores_Other_Lines(string line) =>
        Assert.False(LoginMacroProfiles.TryParse(line, out _, out _));

    [Fact]
    public void Use_Uncomments_The_Template_Line() {
        var command = new Command { Actions = "# Main\n# /mop settingsprofile \"normal-graphics\"\n/mop sound on" };

        Assert.True(LoginMacroProfiles.Use(command, "high"));

        Assert.Equal("# Main\n/mop settingsprofile \"high\"\n/mop sound on", command.Actions);
        Assert.Equal("high", LoginMacroProfiles.ActiveProfile(command));
    }

    [Fact]
    public void Use_Replaces_The_Active_Line_And_Comments_Out_Others() {
        var command = new Command { Actions = "/mop settingsprofile a\r\n/mop sound on\r\n/mop settingsprofile b" };

        Assert.True(LoginMacroProfiles.Use(command, "c"));

        Assert.Equal("/mop settingsprofile \"c\"\r\n/mop sound on\r\n# /mop settingsprofile b", command.Actions);
    }

    [Fact]
    public void Use_Adds_The_Line_When_There_Is_None() {
        var command = new Command { Actions = "/mop sound off" };

        Assert.True(LoginMacroProfiles.Use(command, "low"));
        Assert.Equal("/mop settingsprofile \"low\"\n/mop sound off", command.Actions);

        Assert.False(LoginMacroProfiles.Use(command, "low"));
    }

    [Fact]
    public void CommandsUsing_Ignores_Commented_Lines() {
        var macro = new Macro {
            Commands = [
                new Command { Actions = "/mop settingsprofile \"Low\"" },
                new Command { Actions = "# /mop settingsprofile low" },
                new Command { Actions = "/mop settingsprofile low" },
            ],
        };

        Assert.Equal([0, 2], LoginMacroProfiles.CommandsUsing(macro, "low"));
    }
}

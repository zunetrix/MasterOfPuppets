using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text;

using Xunit;

using ZuneCommon.Bars;

public class QoLBarImportTests {
    private static readonly Vector2 Screen = new(1000, 1000);

    /// <summary>Same encoding as QoL Bar's Export button: GZip, then Base64.</summary>
    private static string Export(string json) {
        var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionMode.Compress, leaveOpen: true))
            gzip.Write(Encoding.UTF8.GetBytes(json));
        return Convert.ToBase64String(output.ToArray());
    }

    private const string BarJson = """
        {"$type":"e","b2":{"$type":"b2","n":"Test","d":4,"p":[0.1,0.2],"co":3,"sL":[
          {"$type":"s2","n":"::h246221##laugh","c":"/laugh\n/cheer","m":1,"cl":4278255611},
          {"$type":"s2","n":"Text##tip","c":"//m99"},
          {"$type":"s2","t":2},
          {"$type":"s2","n":"Cat","t":1,"cH":true,"cC":2,"cSO":true,"sL":[{"$type":"s2","n":"Inner","c":"/wave"}]}
        ]},"v":"2.3.3.10"}
        """;

    [Fact]
    public void Export_String_Converts_A_Bar() {
        var result = QoLBarImporter.FromExportString(Export(BarJson), Screen);

        var bar = Assert.Single(result.Bars);
        Assert.Equal("Test", bar.Name);
        Assert.Equal(new BarPoint(100, 200), bar.Placement.Position); // undocked: fraction of the screen
        Assert.Equal(new BarPoint(0.1f, 0.2f), bar.Placement.Relative); // follows a resize of the game window
        Assert.Equal(3, bar.Layout.Columns);
        Assert.Equal(100, bar.Layout.ButtonWidth); // QoL Bar default, left out of the export
        Assert.Equal(4, bar.Items.Count);
        Assert.Equal(QoLBarImporter.IconSize, bar.Layout.IconSize); // QoL Bar's icon is one text line high
        Assert.Equal(BarSubmenuDirection.Auto, bar.SubmenuDirection); // undocked

        var icon = bar.Items[0];
        Assert.Equal(BarItemKind.Button, icon.Kind);
        Assert.Equal(246221u, icon.Icon!.IconId);
        Assert.True(icon.Icon.HighRes);
        Assert.Equal("laugh", icon.Label);
        Assert.Equal(BarCommandMode.Cycle, icon.Mode);
        Assert.Equal("/laugh\n/cheer", icon.Command);
        Assert.Equal(4278255611u, icon.Color);

        Assert.Equal(("Text", "tip"), (bar.Items[1].Label, bar.Items[1].Tooltip));
        Assert.Null(bar.Items[1].Icon);
        Assert.Equal(BarItemKind.Spacer, bar.Items[2].Kind);

        var category = bar.Items[3];
        Assert.Equal(BarItemKind.Submenu, category.Kind);
        Assert.Equal(2, category.Submenu!.Layout.Columns);
        Assert.True(category.Submenu.StayOpen);
        Assert.True(category.Submenu.OpenOnHover); // "cH"
        Assert.False(category.Submenu.CloseOnLeave);
        Assert.Null(category.Submenu.Direction); // follows the bar
        Assert.Equal("/wave", Assert.Single(category.Submenu.Items).Command);
    }

    [Fact]
    public void Undocked_Bar_Is_Placed_In_Fractions_Of_The_Monitor() {
        // a game window smaller than the monitor: QoL Bar places an undocked bar at p × monitor
        var result = QoLBarImporter.FromExportString(Export(BarJson), new Vector2(1000, 500), monitor: new Vector2(2000, 1000));

        var placement = Assert.Single(result.Bars).Placement;
        Assert.Equal(new BarPoint(200, 200), placement.Position);
        Assert.Equal(new BarPoint(0.2f, 0.4f), placement.Relative);
    }

    [Fact]
    public void Export_String_Notes_What_Was_Dropped() {
        var notes = QoLBarImporter.FromExportString(Export(BarJson), Screen).Notes;

        Assert.DoesNotContain(notes, n => n.Contains("hover")); // open on hover is converted now
        Assert.Contains(notes, n => n.Contains("//m"));
        Assert.DoesNotContain(notes, n => n.Contains("docked")); // this one is undocked
    }

    [Fact]
    public void Export_String_Of_A_Shortcut_Becomes_A_Bar_With_It() {
        var result = QoLBarImporter.FromExportString(Export("""{"$type":"e","s2":{"$type":"s2","n":"Wave","c":"/wave"}}"""), Screen);

        var bar = Assert.Single(result.Bars);
        Assert.Equal("Wave", bar.Name);
        Assert.Equal("/wave", Assert.Single(bar.Items).Command);
    }

    [Theory]
    [InlineData("not base64!")]
    [InlineData("aGVsbG8=")] // base64, not gzip
    public void Export_String_Rejects_Other_Text(string text) =>
        Assert.Throws<FormatException>(() => QoLBarImporter.FromExportString(text, Screen));

    [Fact]
    public void Export_String_Rejects_Old_And_Other_Objects() {
        Assert.Contains("old", Assert.Throws<FormatException>(() =>
            QoLBarImporter.FromExportString(Export("""{"$type":"e","b1":{}}"""), Screen)).Message);
        Assert.Contains("condition set", Assert.Throws<FormatException>(() =>
            QoLBarImporter.FromExportString(Export("""{"$type":"e","cs":{}}"""), Screen)).Message);
    }

    private const string ConfigJson = """
        {"$type":"QoLBar.Configuration, QoLBar","BarCfgs":[
          {"$type":"QoLBar.BarCfg, QoLBar","n":"Main","h":false,"d":2,"a":1,"p":[0.1,-0.1],"c":-1,"sL":[
            {"$type":"QoLBar.ShCfg, QoLBar","n":"::9##Emotes","t":1,"sL":[{"n":"::246221##laugh","t":0,"c":"/mopbr /laugh"}]}]},
          {"$type":"QoLBar.BarCfg, QoLBar","n":"Hidden","h":true,"d":4,"p":[0.5,0.5],"c":2,"sL":[]}
        ],"Version":1}
        """;

    [Fact]
    public void Config_File_Lists_Bars_With_Item_Counts() {
        var bars = QoLBarImporter.ReadConfig(ConfigJson);

        Assert.Equal(["Main", "Hidden"], bars.Select(b => b.Name));
        Assert.Equal([2, 0], bars.Select(b => b.Items));
        Assert.Equal([false, true], bars.Select(b => b.Hidden));
    }

    [Fact]
    public void Config_File_Converts_The_Picked_Bars() {
        var bars = QoLBarImporter.ReadConfig(ConfigJson);
        var result = QoLBarImporter.FromConfig(bars, Screen);

        var main = result.Bars[0];
        Assert.True(main.Enabled);
        Assert.Equal(BarSubmenuDirection.Above, main.SubmenuDirection); // docked at the bottom
        // docked at the bottom, centered: half the width, from the bottom edge (approximate)
        Assert.Equal(new BarPoint(600, 900), main.Placement.Position);
        Assert.Equal(new BarPoint(0.6f, 0.9f), main.Placement.Relative);
        var emotes = Assert.Single(main.Items);
        Assert.Equal((9u, "Emotes"), (emotes.Icon!.IconId, emotes.Label));
        Assert.Equal("/mopbr /laugh", Assert.Single(emotes.Submenu!.Items).Command);
        Assert.Equal(QoLBarImporter.IconSize, emotes.Submenu.Layout.IconSize);

        Assert.False(result.Bars[1].Enabled);
        Assert.Contains(result.Notes, n => n.Contains("hidden"));
        Assert.Contains(result.Notes, n => n.Contains("condition"));
        Assert.Contains(result.Notes, n => n.Contains("docked"));
    }

    [Fact]
    public void Config_File_Rejects_Other_Json() =>
        Assert.Throws<FormatException>(() => QoLBarImporter.ReadConfig("""{"Bars":[]}"""));
}

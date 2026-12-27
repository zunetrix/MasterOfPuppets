using System.Numerics;
using System.Text.Json;

using Xunit;

using ZuneCommon.Bars;
using ZuneCommon.Ui;

public sealed class CustomIconTests : IDisposable {
    private static readonly Vector2 Screen = new(1000, 1000);

    private readonly string _root = Directory.CreateTempSubdirectory("mop-icons-").FullName;
    private readonly string _qol;
    private readonly CustomIconFolder _folder;

    public CustomIconTests() {
        _qol = Directory.CreateDirectory(Path.Combine(_root, "qol")).FullName;
        _folder = new CustomIconFolder(Path.Combine(_root, "icons"));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Icon(string name) => Path.Combine(_folder.FolderPath, name);

    private static QoLBarImportResult Import(QoLBarIcons? icons, params string[] names) {
        var shortcuts = string.Join(",", names.Select(n => $$"""{"n":"{{n}}","iZ":2}"""));
        var bars = QoLBarImporter.ReadConfig($$"""{"BarCfgs":[{"n":"Main","sL":[{{shortcuts}}]}]}""");
        return QoLBarImporter.FromConfig(bars, Screen, icons: icons);
    }

    // model

    [Fact]
    public void Game_Icon_Json_Is_Unchanged_And_An_Image_Adds_The_File() {
        Assert.DoesNotContain("file", JsonSerializer.Serialize(new BarIcon { IconId = 246221 }));

        var json = JsonSerializer.Serialize(new BarIcon { File = "heal.png" });
        Assert.DoesNotContain("Pick", json);
        Assert.Equal(new IconPick(0, "heal.png"), JsonSerializer.Deserialize<BarIcon>(json)!.Pick);
        Assert.Equal(new IconPick(7), JsonSerializer.Deserialize<BarIcon>("""{"id":7,"zoom":1}""")!.Pick);
    }

    [Fact]
    public void Picking_Never_Leaves_Both_An_Id_And_A_File() {
        var icon = new BarIcon { IconId = 5, Zoom = 2 };

        icon.Pick = new IconPick(0, "heal.png");
        Assert.Equal((0u, "heal.png", true), (icon.IconId, icon.File, icon.IsCustom));

        icon.Pick = new IconPick(0); // the game's icon 0
        Assert.Equal((0u, null, false), (icon.IconId, icon.File, icon.IsCustom));
        Assert.Equal(2, icon.Zoom);
    }

    // folder

    [Fact]
    public void Folder_Lists_Images_Only() {
        Assert.Empty(_folder.Files); // not created yet
        Assert.True(_folder.EnsureExists());
        foreach (var name in new[] { "b.PNG", "a.jpg", "notes.txt" }) File.WriteAllText(Icon(name), name);

        _folder.Refresh();
        Assert.Equal(["a.jpg", "b.PNG"], _folder.Files);
        Assert.Equal(Icon("B.png"), _folder.Resolve("B.png"), ignoreCase: true);
    }

    [Fact]
    public void Resolve_Never_Leaves_The_Folder() {
        _folder.EnsureExists();
        var outside = Path.Combine(_root, "outside.png");
        File.WriteAllText(outside, "x");

        Assert.Null(_folder.Resolve(@"..\outside.png"));
        Assert.Null(_folder.Resolve("../outside.png"));
        Assert.Null(_folder.Resolve(outside));
        Assert.Null(_folder.Resolve(""));
        Assert.Null(_folder.Resolve(null));
    }

    [Fact]
    public void Add_Copies_An_Image_From_Elsewhere() {
        var source = Path.Combine(_qol, "heal.png");
        File.WriteAllText(source, "one");

        Assert.Equal("heal.png", _folder.Add(source));
        Assert.Equal("heal.png", _folder.Add(source)); // identical: reused
        File.WriteAllText(source, "two");
        Assert.Equal("heal-2.png", _folder.Add(source)); // another image: never overwrites

        File.Delete(source);
        Assert.Equal(["heal-2.png", "heal.png"], _folder.Files);
        Assert.Equal("one", File.ReadAllText(Icon("heal.png")));
    }

    [Fact]
    public void Add_Uses_An_Image_Of_The_Folder_Without_Copying() {
        _folder.EnsureExists();
        File.WriteAllText(Icon("heal.png"), "one");
        File.WriteAllText(Icon("same.png"), "one");

        Assert.Equal("heal.png", _folder.Add(Icon("heal.png")));
        Assert.Equal("same.png", _folder.Add(Icon("same.png").ToUpperInvariant().Replace("SAME.PNG", "same.png")));
        Assert.Equal(2, Directory.GetFiles(_folder.FolderPath).Length);
    }

    [Fact]
    public void Add_Rejects_Other_Files() {
        var text = Path.Combine(_qol, "notes.txt");
        File.WriteAllText(text, "x");

        Assert.ThrowsAny<IOException>(() => _folder.Add(text));
        Assert.ThrowsAny<IOException>(() => _folder.Add(Path.Combine(_qol, "gone.png")));
        Assert.Empty(_folder.Files);
    }

    [Fact]
    public void Fit_Keeps_Proportions_And_Applies_Zoom_And_Offset() {
        var (min, max) = CustomIconFolder.Fit(Vector2.Zero, new Vector2(40), new Vector2(200, 100), 1, Vector2.Zero);
        Assert.Equal((new Vector2(0, 10), new Vector2(40, 30)), (min, max));

        (min, max) = CustomIconFolder.Fit(Vector2.Zero, new Vector2(40), new Vector2(100, 100), 2, new Vector2(0.25f, 0));
        Assert.Equal((new Vector2(-40, -20), new Vector2(40, 60)), (min, max)); // shows 0.5..1 across, as a game icon would
    }

    // QoL Bar import

    [Fact]
    public void Import_Copies_The_Image_Of_A_Custom_Icon() {
        File.WriteAllText(Path.Combine(_qol, "5.JPG"), "five");
        var icons = new QoLBarIcons(_folder, _qol);

        var result = Import(icons, "::-5##Heal", "::h-5");
        var items = result.Bars[0].Items;

        Assert.Equal("Heal", items[0].Label);
        Assert.Equal(["qol-5.jpg", "qol-5.jpg"], items.Select(i => i.Icon!.File));
        Assert.Equal(2, items[0].Icon!.Zoom);
        Assert.Equal("five", File.ReadAllText(Icon("qol-5.jpg")));
        Assert.Empty(icons.Missing);
        Assert.DoesNotContain(result.Notes, n => n.Contains("custom icon"));
    }

    [Fact]
    public void Import_Reuses_An_Identical_Image_And_Never_Overwrites_Another() {
        File.WriteAllText(Path.Combine(_qol, "5.png"), "five");
        Import(new QoLBarIcons(_folder, _qol), "::-5");
        Assert.Equal("qol-5.png", Import(new QoLBarIcons(_folder, _qol), "::-5").Bars[0].Items[0].Icon!.File);

        File.WriteAllText(Path.Combine(_qol, "5.png"), "FIVE");
        Assert.Equal("qol-5-2.png", Import(new QoLBarIcons(_folder, _qol), "::-5").Bars[0].Items[0].Icon!.File);
        Assert.Equal("five", File.ReadAllText(Icon("qol-5.png")));
        Assert.Equal("FIVE", File.ReadAllText(Icon("qol-5-2.png")));
    }

    [Fact]
    public void Import_Without_The_Images_Lists_Them_And_Never_Points_To_One_Already_Here() {
        _folder.EnsureExists();
        File.WriteAllText(Icon("qol-5.png"), "mine"); // from my own QoL Bar: the string's -5 is another image

        var result = Import(new QoLBarIcons(_folder, sourceFolder: null), "::-5", "::-8");

        Assert.Equal(["qol-5-2.png", "qol-8.png"], result.Bars[0].Items.Select(i => i.Icon!.File));
        Assert.Contains(result.Notes, n => n.Contains("2 custom icon(s)") && n.Contains("qol-5-2.png, qol-8.png"));
    }

    [Fact]
    public void Import_Does_Not_Take_The_Name_Of_A_Missing_Image_Of_Another_Bar() {
        File.WriteAllText(Path.Combine(_qol, "5.png"), "five");
        var existing = Import(new QoLBarIcons(_folder, sourceFolder: null), "::-5").Bars;
        var reserved = BarTree.CustomIconNames(existing);
        Assert.Equal(["qol-5.png"], reserved);

        Assert.Equal("qol-5-2.png", Import(new QoLBarIcons(_folder, _qol, reserved), "::-5").Bars[0].Items[0].Icon!.File);
    }

    [Fact]
    public void Import_Keeps_Icon_0_And_Leaves_Other_Text_Without_Icon() {
        var items = Import(null, "::0##Blank", "::abc", "::-5").Bars[0].Items;

        Assert.Equal((0u, false, "Blank"), (items[0].Icon!.IconId, items[0].Icon!.IsCustom, items[0].Label));
        Assert.Equal((null, "::abc"), (items[1].Icon, items[1].Label));
        Assert.Null(items[2].Icon); // no custom icon folder in this host
    }
}

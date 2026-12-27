using System;
using System.Collections.Generic;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Plugin.Services;

using MasterOfPuppets.Bars;

namespace MasterOfPuppets.Debug;

/// <summary>
/// Test bed for the ZuneCommon bars module. The bars live in memory only (never in the configuration) and are drawn
/// while "Show bars" is on, even with the Debug window closed. Buttons echo their text by default.
/// The editor edits these bars; right-click an item on a bar to open it there.
/// </summary>
internal sealed class BarsDebugWidget : Widget {
    private const int MaxLog = 30;

    private readonly IUiBuilder _uiBuilder;
    private readonly MemoryBarStore _store = new();
    private readonly DebugRunner _runner;
    private readonly BarsService _bars;
    private readonly BarEditorWindow _editor;
    private readonly BarListView _list;
    private readonly List<string> _log = [];
    private bool _drawing;

    public BarsDebugWidget(IUiBuilder uiBuilder, ITextureProvider textures, MacroHandler macroHandler, Configuration config, WindowManager windows,
        CustomIconFolder customIcons) {
        _uiBuilder = uiBuilder;
        _runner = new DebugRunner(new MopBarCommandRunner(macroHandler));
        _bars = new BarsService(_store, textures, _runner, new MopBarConditionEvaluator(config), customIcons);
        _editor = new BarEditorWindow("Bar Editor (debug)###MopBarsDebugEditor", _bars, new MopBarConditionCatalog(config),
            (icon, picked) => windows.Get<IconPickerDialogWindow>().Open(icon, customIcons, picked));
        windows.AddWindow(_editor);
        _list = new BarListView(_editor);

        _bars.CommandRun += (bar, item, text) => AddLog($"[{bar.Name}] {Label(item)}: {text.Replace('\n', '|')}");
        _bars.ItemContextRequested += (bar, item) => {
            AddLog($"[{bar.Name}] right-click {Label(item)}");
            _editor.Open(bar, item);
        };
        ResetSamples();
    }

    public override string? Subtitle => "In-memory sample bars for the ZuneCommon bars module";

    public override void Draw() {
        var drawing = _drawing;
        if (ImGui.Checkbox("Show bars", ref drawing))
            SetDrawing(drawing);

        ImGui.SameLine();
        var execute = _runner.Execute;
        if (ImGui.Checkbox("Execute commands (off: echo only)", ref execute))
            _runner.Execute = execute;

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Edit, "openEditor", "Open the bar editor"))
            _editor.Open(_store.Bars.Count > 0 ? _store.Bars[0] : null);

        ImGui.SameLine();
        if (ImUi.IconButton(FontAwesomeIcon.Undo, "resetSamples", "Reset the sample bars"))
            ResetSamples();

        ImGui.TextDisabled($"Local CID: {LocalCid()}   Store saves: {_store.Saves}");

        _list.Draw();

        ImGui.Spacing();
        if (ImUi.Section("Log", _log.Count)) {
            if (ImUi.IconButton(FontAwesomeIcon.Trash, "clearLog", "Clear"))
                _log.Clear();
            for (var i = _log.Count - 1; i >= 0; i--)
                ImGui.TextUnformatted(_log[i]);
        }
    }

    private void SetDrawing(bool value) {
        if (value == _drawing)
            return;
        _drawing = value;
        if (value)
            _uiBuilder.Draw += _bars.Draw;
        else
            _uiBuilder.Draw -= _bars.Draw;
    }

    private void AddLog(string line) {
        _log.Add($"{DateTime.Now:HH:mm:ss} {line}");
        if (_log.Count > MaxLog)
            _log.RemoveAt(0);
    }

    private static string Label(BarItem item) => item.Label.Length > 0 ? item.Label : $"icon {item.Icon?.File ?? item.Icon?.IconId.ToString()}";

    private static ulong LocalCid() =>
        DalamudApi.PlayerState != null && DalamudApi.PlayerState.IsLoaded ? DalamudApi.PlayerState.ContentId : 0;

    private void ResetSamples() {
        _store.Bars.Clear();
        _bars.Conditions.Clear();

        _store.Bars.Add(new BarConfig {
            Name = "Text buttons",
            Placement = new BarPlacement { Position = new BarPoint(300, 300) },
            Layout = new BarLayout { ButtonWidth = 90 },
            Items = [
                new BarItem { Label = "Hello", Tooltip = "All lines", Command = "/echo Hello from a bar\n// a comment, skipped\n/echo second line" },
                new BarItem { Label = "Cycle", Tooltip = "One line per click", Mode = BarCommandMode.Cycle, Command = "/echo one\n/echo two\n/echo three" },
                new BarItem { Label = "Random", Mode = BarCommandMode.Random, Command = "/echo heads\n/echo tails" },
                new BarItem { Kind = BarItemKind.Spacer },
                new BarItem { Label = "Red", Color = 0xFF5050FF, Command = "/echo red text" },
                new BarItem {
                    Kind = BarItemKind.Submenu, Label = "More >", Tooltip = "Submenu",
                    Submenu = new BarSubmenu {
                        Layout = new BarLayout { Columns = 1, ButtonWidth = 120 },
                        Items = [
                            new BarItem { Label = "Sub one", Command = "/echo submenu one" },
                            new BarItem { Label = "Sub two", Command = "/echo submenu two" },
                            new BarItem {
                                Kind = BarItemKind.Submenu, Label = "Nested >",
                                Submenu = new BarSubmenu {
                                    StayOpen = true,
                                    Layout = new BarLayout { Columns = 3 },
                                    Items = [
                                        IconItem(60042, "Stays open"), IconItem(60043, "Stays open"), IconItem(60044, "Stays open"),
                                    ],
                                },
                            },
                        ],
                    },
                },
            ],
        });

        _store.Bars.Add(new BarConfig {
            Name = "Icon grid",
            Placement = new BarPlacement { Position = new BarPoint(300, 360) },
            Layout = new BarLayout { Columns = 4, IconSize = 36 },
            Items = [
                IconItem(60042, "Plain"),
                IconItem(60043, "Zoomed", icon => icon.Zoom = 1.6f),
                IconItem(60044, "Offset", icon => { icon.Zoom = 1.6f; icon.Offset = new BarPoint(0.15f, 0); }),
                IconItem(60045, "Tinted", tint: 0xFF8080FF),
                IconItem(60046, "High res", icon => icon.HighRes = true),
                new BarItem { Kind = BarItemKind.Spacer, Icon = new BarIcon { IconId = 60047 } },
                IconItem(60048, "In combat only", condition: "incombat"),
                IconItem(60049, "Has target only", condition: "hastarget"),
            ],
        });

        var cid = LocalCid();
        _store.Bars.Add(new BarConfig {
            Name = "This character",
            Condition = $"cid == {cid}",
            Placement = new BarPlacement { Position = new BarPoint(300, 460) },
            Items = [new BarItem { Label = $"Only on CID {cid}", Command = "/echo shown by cid" }],
        });

        _store.Bars.Add(new BarConfig {
            Name = "In combat",
            Condition = "incombat",
            Placement = new BarPlacement { Position = new BarPoint(300, 510) },
            Items = [new BarItem { Label = "In combat", Command = "/echo in combat" }],
        });

        _store.Bars.Add(new BarConfig {
            Name = "Never (cid == 1)",
            Condition = "cid == 1",
            Placement = new BarPlacement { Position = new BarPoint(300, 560) },
            Items = [new BarItem { Label = "You should not see this" }],
        });
    }

    private static BarItem IconItem(uint iconId, string label, Action<BarIcon>? configure = null, uint tint = 0xFFFFFFFF, string condition = "") {
        var icon = new BarIcon { IconId = iconId };
        configure?.Invoke(icon);
        return new BarItem { Label = label, Icon = icon, Color = tint, Condition = condition, Command = $"/echo {label} ({iconId})" };
    }

    private sealed class MemoryBarStore : IBarStore {
        public IList<BarConfig> Bars { get; } = new List<BarConfig>();
        public int Saves { get; private set; }

        public void Save() => Saves++;
    }

    /// <summary>Echoes the text to the chat log, or runs it through the real MOP runner.</summary>
    private sealed class DebugRunner : IBarCommandRunner {
        private readonly IBarCommandRunner _inner;

        public DebugRunner(IBarCommandRunner inner) {
            _inner = inner;
        }

        public bool Execute { get; set; }

        public void Run(string text, BarItem source) {
            if (Execute) {
                _inner.Run(text, source);
                return;
            }
            foreach (var line in text.Split('\n'))
                Chat.Print($"[Bars] {line}");
        }
    }
}

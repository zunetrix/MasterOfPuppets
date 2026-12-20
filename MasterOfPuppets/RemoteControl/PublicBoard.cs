using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

using MasterOfPuppets.Ipc;

namespace MasterOfPuppets.RemoteControl;

/// <summary>
/// The public board (<c>/board</c>): buttons anyone with the link can press, without the token. The admin chooses
/// them and how they are laid out; a visitor only sends an action id, never a command, so nothing else can be run
/// from the public side. Kept by the client that hosts the server (not synced to the other clients).
/// </summary>
internal sealed class PublicBoardConfig {
    public bool Enabled { get; set; } = false;
    public string Title { get; set; } = "MoP Board";
    public List<PublicBoardAction> Actions { get; set; } = new();
    /// <summary>Next action id; ids are never handed out twice, so an old page cannot press a different button.</summary>
    public int NextActionId { get; set; } = 1;

    // Defaults for visitors (each visitor can still change columns and size on their own page)
    /// <summary>"auto" or a column count, see <see cref="PublicBoard.ColumnChoices"/>.</summary>
    public string Columns { get; set; } = PublicBoard.Auto;
    /// <summary>Per-category override of <see cref="Columns"/>; a missing category or "auto" inherits it.</summary>
    public Dictionary<string, string> CategoryColumns { get; set; } = new();
    /// <summary>compact | standard | large</summary>
    public string Density { get; set; } = "standard";
    /// <summary>all | text_only | icon_only</summary>
    public string DisplayMode { get; set; } = "all";
    /// <summary>Action ids shown on the Favorites tab.</summary>
    public List<int> Favorites { get; set; } = new();

    public PublicBoardLayout Layout { get; set; } = new();

    /// <summary>Sites allowed to show /board in an iframe (CSP frame-ancestors). Empty = no site.</summary>
    public string EmbedOrigins { get; set; } = string.Empty;
}

internal sealed class PublicBoardAction {
    /// <summary>Stable id the public page sends; never reused.</summary>
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>Text command broadcast to every client (this one included), e.g. <c>/clap</c> or <c>/gearset change 1</c>.</summary>
    public string Command { get; set; } = string.Empty;
    public string Category { get; set; } = PublicBoard.DefaultCategory;
    /// <summary>Game icon id, 0 = text-only key.</summary>
    public uint IconId { get; set; }
    public bool Enabled { get; set; } = true;
    public bool ShowIcon { get; set; } = true;
    public bool ShowText { get; set; } = true;
}

/// <summary>Custom layout: sections → columns (relative width) → blocks (rows × cols) → slots (an action id each).</summary>
internal sealed class PublicBoardLayout {
    /// <summary>Shows the Layout tab on the public page.</summary>
    public bool Enabled { get; set; }
    /// <summary>Opens the public page on the Layout tab.</summary>
    public bool DefaultView { get; set; }
    public List<PublicBoardSection> Sections { get; set; } = new();
}

internal sealed class PublicBoardSection {
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public List<PublicBoardColumn> Columns { get; set; } = new();
}

internal sealed class PublicBoardColumn {
    public string Id { get; set; } = string.Empty;
    public int Width { get; set; } = 1;
    public List<PublicBoardBlock> Blocks { get; set; } = new();
}

internal sealed class PublicBoardBlock {
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int Rows { get; set; } = 4;
    public int Cols { get; set; } = 2;
    /// <summary>Rows × Cols action ids, row by row; null = empty slot.</summary>
    public List<int?> Slots { get; set; } = new();
}

/// <summary>Reads and changes <see cref="Configuration.PublicBoard"/>. Call from the framework thread.</summary>
[AutoConstruct]
internal sealed partial class PublicBoard {
    public const string DefaultCategory = "General";
    public const int MaxCommandLength = 500;
    public const string Auto = "auto";
    public static readonly string[] ColumnChoices = [Auto, "4", "6", "8", "10", "12"];
    public static readonly string[] DensityChoices = ["compact", "standard", "large"];
    public static readonly string[] DisplayModeChoices = ["all", "text_only", "icon_only"];

    private const int MaxTitle = 60;
    private const int MaxSections = 30;
    private const int MaxColumns = 6;
    private const int MaxBlocks = 30;
    private const int MaxRows = 12;
    private const int MaxCols = 12;
    private const int MaxWidth = 4;

    private readonly Configuration _config;
    private readonly IpcProvider _ipcProvider;

    public PublicBoardConfig Board => _config.PublicBoard;

    /// <summary>What the public page sees: enabled actions (without their commands), defaults and layout.</summary>
    public PublicBoardResponse PublicView() {
        var enabled = Board.Actions.Where(IsLive).ToList();
        var ids = enabled.Select(a => a.Id).ToHashSet();
        var layout = Board.Layout;
        var hasLayout = layout.Enabled && layout.Sections.Count > 0;

        return new PublicBoardResponse {
            Title = Board.Title,
            Columns = Board.Columns,
            CategoryColumns = Board.CategoryColumns,
            Density = Board.Density,
            DisplayMode = Board.DisplayMode,
            Favorites = Board.Favorites.Where(ids.Contains).ToArray(),
            Actions = enabled.Select(a => new PublicBoardActionResponse {
                Id = a.Id,
                Name = a.Name,
                Category = CategoryOf(a),
                IconId = a.ShowIcon ? a.IconId : 0,
                ShowText = a.ShowText,
            }).ToArray(),
            // disabled or deleted actions become empty slots
            Layout = !hasLayout ? null : new PublicLayoutResponse {
                DefaultView = layout.DefaultView,
                Sections = layout.Sections.Select(s => new PublicBoardSection {
                    Title = s.Title,
                    Columns = s.Columns.Select(c => new PublicBoardColumn {
                        Width = c.Width,
                        Blocks = c.Blocks.Select(b => new PublicBoardBlock {
                            Title = b.Title,
                            Rows = b.Rows,
                            Cols = b.Cols,
                            Slots = b.Slots.Select(id => id is { } v && ids.Contains(v) ? id : null).ToList(),
                        }).ToList(),
                    }).ToList(),
                }).ToArray(),
            },
        };
    }

    /// <summary>
    /// Broadcasts the command of an enabled action to the local clients and returns it (the server forwards it to
    /// remote clients too). Null when the board is off or the action is unknown or off.
    /// </summary>
    public string? Execute(int id) {
        if (!Board.Enabled) return null;
        var action = Board.Actions.FirstOrDefault(a => a.Id == id);
        if (action == null || !IsLive(action)) return null;

        _ipcProvider.EnqueueMacroActions(action.Command, includeSelf: true);
        return action.Command;
    }

    public PublicBoardAction Add(string name, string command, string category, uint iconId) {
        var action = new PublicBoardAction {
            Id = TakeId(),
            Name = name.Trim(),
            Command = Clean(command),
            Category = string.IsNullOrWhiteSpace(category) ? DefaultCategory : category.Trim(),
            IconId = iconId,
        };
        Board.Actions.Add(action);
        return action;
    }

    public void Remove(PublicBoardAction action) {
        Board.Actions.Remove(action);
        Board.Favorites.Remove(action.Id);
    }

    /// <summary>Adds the emotes this character has unlocked whose command is not on the board yet. Returns how many.</summary>
    public int ImportUnlockedEmotes() {
        var known = Board.Actions.Select(a => a.Command).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var added = 0;
        foreach (var emote in EmoteHelper.GetAllowedItems()) {
            // internal emotes run through /mopbr: they are not plain text commands
            if (emote.Category == "InternalEmote" || string.IsNullOrWhiteSpace(emote.TextCommand)) continue;
            if (!known.Add(emote.TextCommand)) continue;
            Add(emote.ActionName, emote.TextCommand, emote.Category ?? DefaultCategory, emote.IconId);
            added++;
        }
        return added;
    }

    /// <summary>The whole board, commands included (admin API).</summary>
    public PublicBoardAdminDto AdminView() => new() {
        Enabled = Board.Enabled,
        Title = Board.Title,
        NextId = Board.NextActionId,
        Columns = Board.Columns,
        CategoryColumns = new Dictionary<string, string>(Board.CategoryColumns),
        Density = Board.Density,
        DisplayMode = Board.DisplayMode,
        Favorites = Board.Favorites.ToArray(),
        EmbedOrigins = Board.EmbedOrigins,
        EmbedPolicy = FrameAncestorsPolicy.Build(Board.EmbedOrigins),
        Layout = Board.Layout,
        Actions = Board.Actions.Select(a => new PublicBoardAdminActionDto {
            Id = a.Id, Name = a.Name, Command = a.Command, Category = a.Category, IconId = a.IconId,
            Enabled = a.Enabled, ShowIcon = a.ShowIcon, ShowText = a.ShowText,
        }).ToArray(),
    };

    /// <summary>
    /// Replaces what is given (admin API). Actions keep their id when it is given and not repeated; new ones get a
    /// fresh id. Actions without a command are dropped; favorites and slots pointing at a missing action are cleared.
    /// </summary>
    public void Replace(PublicBoardAdminDto dto) {
        if (dto.Enabled is { } enabled) Board.Enabled = enabled;
        if (dto.Title != null) Board.Title = Cut(dto.Title, MaxTitle);
        if (dto.Columns != null) Board.Columns = Choice(dto.Columns, ColumnChoices, Auto);
        if (dto.Density != null) Board.Density = Choice(dto.Density, DensityChoices, "standard");
        if (dto.DisplayMode != null) Board.DisplayMode = Choice(dto.DisplayMode, DisplayModeChoices, "all");
        if (dto.EmbedOrigins != null) Board.EmbedOrigins = string.Join(' ', FrameAncestorsPolicy.ParseOrigins(dto.EmbedOrigins));
        if (dto.CategoryColumns != null) {
            Board.CategoryColumns = dto.CategoryColumns
                .Where(kv => !string.IsNullOrWhiteSpace(kv.Key))
                .Select(kv => (Key: Cut(kv.Key, 40), Value: Choice(kv.Value, ColumnChoices, Auto)))
                .Where(kv => kv.Value != Auto)
                .GroupBy(kv => kv.Key)
                .ToDictionary(g => g.Key, g => g.First().Value);
        }

        if (dto.Actions != null) ReplaceActions(dto.Actions);
        if (dto.Favorites != null) Board.Favorites = dto.Favorites.Distinct().ToList();
        if (dto.Layout != null) Board.Layout = SanitizeLayout(dto.Layout);

        // nothing may point at an action that is gone
        var ids = Board.Actions.Select(a => a.Id).ToHashSet();
        Board.Favorites.RemoveAll(id => !ids.Contains(id));
        foreach (var block in Board.Layout.Sections.SelectMany(s => s.Columns).SelectMany(c => c.Blocks))
            for (var i = 0; i < block.Slots.Count; i++)
                if (block.Slots[i] is { } id && !ids.Contains(id)) block.Slots[i] = null;
    }

    private void ReplaceActions(PublicBoardAdminActionDto[] given) {
        // ids given by the page stay; the counter moves past all of them
        var maxGiven = given.Select(a => a.Id ?? 0).DefaultIfEmpty(0).Max();
        Board.NextActionId = Math.Max(Board.NextActionId, maxGiven + 1);

        var used = new HashSet<int>();
        var actions = new List<PublicBoardAction>();
        foreach (var a in given) {
            if (string.IsNullOrWhiteSpace(a.Command)) continue;
            var id = a.Id is { } g && g > 0 && used.Add(g) ? g : TakeId();
            used.Add(id);
            actions.Add(new PublicBoardAction {
                Id = id,
                Name = Cut(a.Name ?? a.Command, MaxTitle),
                Command = Clean(a.Command),
                Category = string.IsNullOrWhiteSpace(a.Category) ? DefaultCategory : Cut(a.Category, 40),
                IconId = a.IconId ?? 0,
                Enabled = a.Enabled ?? true,
                ShowIcon = a.ShowIcon ?? true,
                ShowText = a.ShowText ?? true,
            });
        }
        Board.Actions = actions;
    }

    private static PublicBoardLayout SanitizeLayout(PublicBoardLayout input) {
        var output = new PublicBoardLayout { Enabled = input.Enabled, DefaultView = input.DefaultView };
        foreach (var section in (input.Sections ?? []).Take(MaxSections)) {
            if (section == null) continue;
            var columns = new List<PublicBoardColumn>();
            foreach (var column in (section.Columns ?? []).Take(MaxColumns)) {
                if (column == null) continue;
                var blocks = new List<PublicBoardBlock>();
                foreach (var block in (column.Blocks ?? []).Take(MaxBlocks)) {
                    if (block == null) continue;
                    var rows = Math.Clamp(block.Rows, 1, MaxRows);
                    var cols = Math.Clamp(block.Cols, 1, MaxCols);
                    var slots = Enumerable.Range(0, rows * cols)
                        .Select(i => block.Slots != null && i < block.Slots.Count && block.Slots[i] is > 0 ? block.Slots[i] : null)
                        .ToList();
                    blocks.Add(new PublicBoardBlock {
                        Id = CleanId(block.Id, "b"), Title = Cut(block.Title, MaxTitle), Rows = rows, Cols = cols, Slots = slots,
                    });
                }
                columns.Add(new PublicBoardColumn { Id = CleanId(column.Id, "c"), Width = Math.Clamp(column.Width, 1, MaxWidth), Blocks = blocks });
            }
            if (columns.Count == 0) columns.Add(new PublicBoardColumn { Id = CleanId(null, "c") });
            output.Sections.Add(new PublicBoardSection { Id = CleanId(section.Id, "s"), Title = Cut(section.Title, MaxTitle), Columns = columns });
        }
        return output;
    }

    private static bool IsLive(PublicBoardAction a) => a.Enabled && !string.IsNullOrWhiteSpace(a.Command);

    private static string CategoryOf(PublicBoardAction a) => string.IsNullOrWhiteSpace(a.Category) ? DefaultCategory : a.Category;

    private int TakeId() {
        var max = Board.Actions.Count == 0 ? 0 : Board.Actions.Max(a => a.Id);
        var id = Math.Max(Board.NextActionId, max + 1);
        Board.NextActionId = id + 1;
        return id;
    }

    private static string Choice(string? value, string[] allowed, string fallback) {
        var v = value?.Trim().ToLowerInvariant();
        return v != null && allowed.Contains(v) ? v : fallback;
    }

    private static string Cut(string? value, int max) {
        var v = (value ?? string.Empty).Trim();
        return v.Length > max ? v[..max] : v;
    }

    // ids only name layout parts for the editor: letters, digits, _ and -
    private static string CleanId(string? value, string prefix) {
        var clean = new string((value ?? string.Empty).Where(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-').Take(32).ToArray());
        return clean.Length > 0 ? clean : prefix + "_" + Guid.NewGuid().ToString("N")[..6];
    }

    private static string Clean(string command) {
        command = command.Trim();
        return command.Length > MaxCommandLength ? command[..MaxCommandLength] : command;
    }
}

// Public API (no token)

internal sealed class PublicBoardResponse {
    [JsonPropertyName("title")] public string Title { get; init; } = string.Empty;
    [JsonPropertyName("columns")] public string Columns { get; init; } = PublicBoard.Auto;
    [JsonPropertyName("categoryColumns")] public Dictionary<string, string> CategoryColumns { get; init; } = new();
    [JsonPropertyName("density")] public string Density { get; init; } = "standard";
    [JsonPropertyName("displayMode")] public string DisplayMode { get; init; } = "all";
    [JsonPropertyName("favorites")] public int[] Favorites { get; init; } = [];
    [JsonPropertyName("actions")] public PublicBoardActionResponse[] Actions { get; init; } = [];
    /// <summary>Null when the admin has no layout or turned it off.</summary>
    [JsonPropertyName("layout")] public PublicLayoutResponse? Layout { get; init; }
}

internal sealed class PublicBoardActionResponse {
    [JsonPropertyName("id")] public int Id { get; init; }
    [JsonPropertyName("name")] public string Name { get; init; } = string.Empty;
    [JsonPropertyName("category")] public string Category { get; init; } = string.Empty;
    /// <summary>0 = no icon (none set, or the admin hid it).</summary>
    [JsonPropertyName("iconId")] public uint IconId { get; init; }
    [JsonPropertyName("showText")] public bool ShowText { get; init; } = true;
}

internal sealed class PublicLayoutResponse {
    [JsonPropertyName("defaultView")] public bool DefaultView { get; init; }
    [JsonPropertyName("sections")] public PublicBoardSection[] Sections { get; init; } = [];
}

// Admin API (token): GET returns it whole, PUT replaces what is given

internal sealed class PublicBoardAdminDto {
    [JsonPropertyName("enabled")] public bool? Enabled { get; init; }
    [JsonPropertyName("title")] public string? Title { get; init; }
    /// <summary>Read only: the id the next new action gets (pages give new actions ids from here).</summary>
    [JsonPropertyName("nextId")] public int? NextId { get; init; }
    [JsonPropertyName("columns")] public string? Columns { get; init; }
    [JsonPropertyName("categoryColumns")] public Dictionary<string, string>? CategoryColumns { get; init; }
    [JsonPropertyName("density")] public string? Density { get; init; }
    [JsonPropertyName("displayMode")] public string? DisplayMode { get; init; }
    [JsonPropertyName("favorites")] public int[]? Favorites { get; init; }
    [JsonPropertyName("embedOrigins")] public string? EmbedOrigins { get; init; }
    /// <summary>Read only: the frame-ancestors value sent for /board.</summary>
    [JsonPropertyName("embedPolicy")] public string? EmbedPolicy { get; init; }
    [JsonPropertyName("layout")] public PublicBoardLayout? Layout { get; init; }
    [JsonPropertyName("actions")] public PublicBoardAdminActionDto[]? Actions { get; init; }
}

internal sealed class PublicBoardAdminActionDto {
    [JsonPropertyName("id")] public int? Id { get; init; }
    [JsonPropertyName("name")] public string? Name { get; init; }
    [JsonPropertyName("command")] public string Command { get; init; } = string.Empty;
    [JsonPropertyName("category")] public string? Category { get; init; }
    [JsonPropertyName("iconId")] public uint? IconId { get; init; }
    [JsonPropertyName("enabled")] public bool? Enabled { get; init; }
    [JsonPropertyName("showIcon")] public bool? ShowIcon { get; init; }
    [JsonPropertyName("showText")] public bool? ShowText { get; init; }
}

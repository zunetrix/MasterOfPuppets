using System;
using System.Collections.Generic;
using System.Globalization;

namespace MasterOfPuppets;

public class GameSettingsSnapshot {
    public Dictionary<string, uint> UIntSettings { get; set; } = new();
    public Dictionary<string, float> FloatSettings { get; set; } = new();
    public Dictionary<string, string> StringSettings { get; set; } = new();
}

public class GameSettingsProfile {
    public string Name { get; set; } = string.Empty;
    public GameSettingsSnapshot System { get; set; } = new();
    public GameSettingsSnapshot Ui { get; set; } = new();
    public GameSettingsSnapshot UiControl { get; set; } = new();

    public GameSettingsProfile Clone() {
        return new GameSettingsProfile {
            Name = Name,
            System = CloneSnapshot(System),
            Ui = CloneSnapshot(Ui),
            UiControl = CloneSnapshot(UiControl)
        };
    }

    /// <summary>Every stored value as display text, with the config it belongs to.</summary>
    public Dictionary<string, (GameSettingsSource Source, string Value)> Values() {
        var values = new Dictionary<string, (GameSettingsSource, string)>(StringComparer.OrdinalIgnoreCase);
        void add(GameSettingsSnapshot snapshot, GameSettingsSource source) {
            foreach (var kv in snapshot.UIntSettings) values.TryAdd(kv.Key, (source, kv.Value.ToString()));
            foreach (var kv in snapshot.FloatSettings) values.TryAdd(kv.Key, (source, kv.Value.ToString("0.####", CultureInfo.InvariantCulture)));
            foreach (var kv in snapshot.StringSettings) values.TryAdd(kv.Key, (source, kv.Value));
        }
        add(System, GameSettingsSource.System);
        add(Ui, GameSettingsSource.Ui);
        add(UiControl, GameSettingsSource.UiControl);
        return values;
    }

    private GameSettingsSnapshot CloneSnapshot(GameSettingsSnapshot snapshot) {
        return new GameSettingsSnapshot {
            UIntSettings = new Dictionary<string, uint>(snapshot.UIntSettings),
            FloatSettings = new Dictionary<string, float>(snapshot.FloatSettings),
            StringSettings = new Dictionary<string, string>(snapshot.StringSettings)
        };
    }
}

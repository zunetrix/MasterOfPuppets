using Dalamud.Interface;

namespace MasterOfPuppets;

/// <summary>Theme selector + editor (<see cref="ThemeEditor"/>).</summary>
public class AppearanceSettingsWidget : Widget {
    private readonly ThemeEditor _themeEditor;

    internal AppearanceSettingsWidget(Plugin plugin) {
        _themeEditor = new ThemeEditor(plugin.Config, plugin.ConfigSync.Save);
    }

    public override void Draw() {
        using (ImUi.Card("Theme", FontAwesomeIcon.Palette))
            _themeEditor.DrawSelector();

        _themeEditor.DrawEditor();
    }
}

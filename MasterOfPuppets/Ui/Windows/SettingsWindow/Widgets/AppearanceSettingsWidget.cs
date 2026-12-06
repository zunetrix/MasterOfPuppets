using Dalamud.Interface;

namespace MasterOfPuppets;

/// <summary>Theme selector + editor (<see cref="ThemeEditor"/>).</summary>
internal class AppearanceSettingsWidget : Widget {
    private readonly ThemeEditor _themeEditor;

    public AppearanceSettingsWidget(Configuration config, ConfigSync configSync) {
        _themeEditor = new ThemeEditor(config, configSync.Save);
    }

    public override void Draw() {
        using (ImUi.Card("Theme", FontAwesomeIcon.Palette))
            _themeEditor.DrawSelector();

        _themeEditor.DrawEditor();
    }
}

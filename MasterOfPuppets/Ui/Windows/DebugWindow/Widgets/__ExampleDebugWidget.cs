namespace MasterOfPuppets.Debug;

internal sealed class ExampleDebugWidget : Widget {
    private Configuration Config { get; }

    public ExampleDebugWidget(Configuration config) {
        Config = config;
    }

    public override void Draw() {
        DalamudApi.PluginLog.Debug($"{Config.AllowResize}");
    }
}

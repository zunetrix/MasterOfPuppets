namespace MasterOfPuppets.Debug;

public sealed class ExampleDebugWidget : Widget {
    private Configuration Config { get; }

    internal ExampleDebugWidget(Configuration config) {
        Config = config;
    }

    public override void Draw() {
        DalamudApi.PluginLog.Debug($"{Config.AllowResize}");
    }
}

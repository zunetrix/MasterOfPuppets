using System;
using System.Threading.Tasks;

namespace MasterOfPuppets;

public class MultiboxManager {
    /// <summary>Name fragment of the mutex the game creates to block a second client.</summary>
    private const string GameMutexName = "6AA83AB5-BAC4-4a36-9F66-A309770760CB_ffxiv_game0";

    private readonly Plugin _plugin;

    public MultiboxManager(Plugin plugin) {
        _plugin = plugin;

        if (_plugin.Config.MultiboxEnabled)
            RemoveMutexes();
    }

    public static void RemoveMutexes() {
        Task.Run(() => {
            foreach (var handle in WindowsApi.EnumCurrentProcessHandles()) {
                if (WindowsApi.GetObjectTypeName(handle) != "Mutant") continue;

                var name = WindowsApi.GetObjectName(handle);
                if (!name.Contains(GameMutexName, StringComparison.Ordinal)) continue;

                DalamudApi.PluginLog.Debug($"[Multibox] Close Mutex: {handle:X} '{name}'");
                WindowsApi.CloseHandle(handle);
            }
        });
    }
}

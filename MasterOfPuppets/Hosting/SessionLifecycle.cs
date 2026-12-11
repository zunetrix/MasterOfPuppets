using System;
using System.Threading;
using System.Threading.Tasks;

using Dalamud.Plugin.Services;

using MasterOfPuppets.Ipc;

namespace MasterOfPuppets.Hosting;

/// <summary>
/// Reacts to the plugin start and to the game login/logout: windows to open, auto-login, the login macro,
/// telling the peers this client came or left, and turning the VFX/render hacks off at the title screen.
/// </summary>
[AutoConstruct]
internal sealed partial class SessionLifecycle : IHostedService {
    private readonly Configuration _config;
    private readonly IClientState _clientState;
    private readonly IUiNavigator _ui;
    private readonly IpcProvider _ipcProvider;
    private readonly AutoLoginManager _autoLogin;
    private readonly MacroHandler _macroHandler;
    private readonly GameVfxManager _vfx;
    private readonly GameRenderManager _render;

    public Task StartAsync(CancellationToken cancellationToken) {
        _clientState.Login += OnLogin;
        _clientState.Logout += OnLogout;

        if (_config.OpenOnStartup)
            _ui.OpenMainWindow(focus: false);

        // plugin updated while logged in: OnLogin will not run before the next login
        if (_clientState.IsLoggedIn && Changelog.HasUnseen(_config))
            _ui.OpenChangelog(focus: false);

        if (AutoLoginPlanner.HasEnabledCandidates(_config.Characters) && !_clientState.IsLoggedIn)
            _autoLogin.Start();

        if (_clientState.IsLoggedIn)
            ReadUnlockedStateSoon();

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) {
        _clientState.Logout -= OnLogout;
        _clientState.Login -= OnLogin;
        return Task.CompletedTask;
    }

    private void OnLogin() {
        _autoLogin.Stop();
        ReadUnlockedStateSoon();

        if (_config.OpenOnLogin)
            _ui.OpenMainWindow(focus: false);

        if (_config.RunLoginMacro)
            _macroHandler.ExecuteMacro(_config.OnLoginMacro);
    }

    /// <summary>Reads this client's unlocked state once, a few seconds after login (its stamp goes to the peers).</summary>
    private void ReadUnlockedStateSoon() =>
        DalamudApi.Framework.RunOnTick(_ipcProvider.RefreshLocalUnlockedState, TimeSpan.FromSeconds(3));

    private void OnLogout(int type, int code) {
        _ui.CloseMainWindow();

        // block-all also redirects the title/lobby VFX and slows down the next login; the login macro can turn it back on
        if (_vfx.Enabled)
            _vfx.SetBlocking(false);

        if (_render.Enabled)
            _render.SetDisableRendering(false);
    }
}

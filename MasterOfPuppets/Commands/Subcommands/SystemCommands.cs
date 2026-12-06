using System;
using System.Linq;

using Dalamud.Interface.ImGuiNotification;

using MasterOfPuppets.Camera;
using MasterOfPuppets.RemoteControl;
using MasterOfPuppets.Util;

namespace MasterOfPuppets;

/// <summary>/mop subcommands: Game settings, render/camera hacks, client, plugins and remote control.</summary>
[AutoConstruct]
internal sealed partial class SystemCommands : ISubcommandGroup {
    private readonly KeyboardBroadcastManager _keyboardBroadcast;
    private readonly Configuration _config;
    private readonly IUiNavigator _ui;
    private readonly GameWindowManager _gameWindow;
    private readonly GameCameraManager _camera;
    private readonly GameRenderManager _render;
    private readonly GameVfxManager _vfx;
    private readonly Lazy<RemoteControlHost> _remoteControl;

    public void Register(SubcommandRegistry r) {
        r.Add("keybroadcast", ctx => ctx.Switch(1, _keyboardBroadcast.EnableBroadcast, _keyboardBroadcast.DisableBroadcast, _keyboardBroadcast.ToggleBroadcast))
            .Alias("kb")
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                TextCommand = "/mop keybroadcast on|off|toggle",
                SuggestionCommand = "/mop keybroadcast ",
                Example = """
                /mop keybroadcast on
                /mop keybroadcast off
                /mop keybroadcast toggle

                Broadcast:
                /mopbr /mop keybroadcast on
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Enable or disable keyboard broadcast on this client. Use /mopbr to toggle all clients at once.
                """
            });

        r.Add("sound", ctx => ctx.Switch(1,
        () => GameSettingsManager.SetSoundMaster(0),
        () => GameSettingsManager.SetSoundMaster(1),
        () => GameSettingsManager.SetSoundMaster(DalamudApi.GameConfig.System.GetUInt("IsSndMaster") == 1u ? 0u : 1u)))
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Settings,
                TextCommand = "/mop sound on|off|toggle",
                SuggestionCommand = "/mop sound ",
                Example = """
                /mop sound on
                /mop sound off
                /mop sound toggle

                Broadcast:
                /mopbr /mop sound on
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Enable or disable sound. Use /mopbr to toggle all clients at once.
                """
            });

        r.Add("objectquantity", ctx => {
            if (!Enum.TryParse<SettingsDisplayObjectLimitType>(ctx[1], ignoreCase: true, out var limit) || !Enum.IsDefined(limit)) {
                ctx.Fail(ctx[1]);
                return;
            }
            GameSettingsManager.SetDisplayObjectLimit(limit);
        })
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Settings,
                TextCommand = "/mop objectquantity <0-5>",
                SuggestionCommand = "/mop objectquantity ",
                Example = """
                /mop objectquantity 3

                Broadcast:
                /mopbr /mop objectquantity 3
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Sets the display object limit on all local clients.
                    0 - Automatic
                    1 - Maximum
                    2 - High
                    3 - Normal
                    4 - Low
                    5 - Minimum
                """
            });

        r.Add("settingsprofile", ctx => {
            var profile = _config.GameSettingsProfiles.FirstOrDefault(p => string.Equals(p.Name, ctx[1], StringComparison.OrdinalIgnoreCase));
            if (profile == null) {
                ctx.Error($"Game settings profile not found: {ctx[1]}");
                return;
            }
            GameSettingsManager.ApplyProfile(profile, _config.GameSettingsProfileKeys);
        })
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.Settings,
                TextCommand = "/mop settingsprofile \"profile name\"",
                SuggestionCommand = "/mop settingsprofile \"\"",
                Example = """
                /mop settingsprofile low
                /mop settingsprofile high
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Changes the game settings according to those saved in the profile.

                When using this command together with "/mop layout", keep in mind that the order in which they're used can affect the screen resolution
                """
            });

        r.Add("layout", ctx => {
            if (!ctx.Has(1)) {
                _ui.TogglePage(Pages.WindowLayout);
                return;
            }
            _gameWindow.ApplyWindowLayout(ctx[1]);
        })
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                TextCommand = "/mop layout \"Layout Name\"",
                SuggestionCommand = "/mop layout ",
                Example = """
                /mop layout "my layout"
                /mop layout minimal
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Manage window size and position layouts for all clients.
                """
            })
            .Doc(new MopAction {
                Category = MopActionCategory.Interface,
                TextCommand = "/mop layout",
                SuggestionCommand = "/mop layout",
                Example = """
                /mop layout
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Toggle layout window
                """
            });

        r.Add("camhack", ctx => ctx.Switch(1, () => _camera.EnableCamHighHeight(), () => _camera.Disable(), () => _camera.Toggle()))
            .Alias("ch")
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.RenderAndCamera,
                TextCommand = "/mop camhack on|off|toggle",
                SuggestionCommand = "/mop camhack ",
                Example = """
                /mop camhack on
                /mop camhack off
                /mop camhack toggle
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Enables or disables high-altitude camera override.
                """
            });

        r.Add("renderhack", ctx => ctx.Switch(1,
        () => _render.SetDisableRendering(true),
        () => _render.SetDisableRendering(false),
        () => _render.SetDisableRendering(!_render.Enabled)))
            .Alias("rh")
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.RenderAndCamera,
                TextCommand = "/mop renderhack on|off|toggle",
                SuggestionCommand = "/mop renderhack ",
                Example = """
                /mop renderhack on
                /mop renderhack off
                /mop renderhack toggle
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Enables or disables game render to save computer resources.
                """
            });

        r.Add("vfxhack", ctx => ctx.Switch(1,
        () => _vfx.SetBlocking(true),
        () => _vfx.SetBlocking(false),
        () => _vfx.SetBlocking(!_vfx.Enabled)))
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.RenderAndCamera,
                TextCommand = "/mop vfxhack on|off|toggle",
                SuggestionCommand = "/mop vfxhack ",
                Example = """
                /mop vfxhack on
                /mop vfxhack off
                /mop vfxhack toggle
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Blocks all new game VFX (spells, abilities, environment effects) to save GPU resources.
                Effects already playing are not removed.
                """
            });

        r.Add("vfxlist", ctx => ctx.Switch(1,
        () => _vfx.SetListBlocking(true),
        () => _vfx.SetListBlocking(false),
        () => _vfx.SetListBlocking(!_vfx.ListEnabled)))
            .Requires(1)
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.RenderAndCamera,
                TextCommand = "/mop vfxlist on|off|toggle",
                SuggestionCommand = "/mop vfxlist ",
                Example = """
                /mop vfxlist on
                /mop vfxlist off
                /mop vfxlist toggle

                Single character:
                /mopbrc "Character Name" /mop vfxlist on
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Blocks only the VFX paths configured in Settings > Multibox > VFX block list.
                The list is shared between clients, each client chooses whether to apply it.
                """
            });

        r.Add("logout", _ => GameExitManager.Logout())
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.ExitActions,
                TextCommand = "/mop logout",
                SuggestionCommand = "/mop logout",
                Example = """
                /mop logout

                Broadcast:
                /mopbr /mop logout
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Logs out the character to the character selection screen.
                """
            });

        r.Add("shutdown", _ => GameExitManager.Shutdown())
            .Doc(new MopAction {
                Category = MopActionCategory.PluginCommand,
                SubCategory = MopActionSubCategory.ExitActions,
                TextCommand = "/mop shutdown",
                SuggestionCommand = "/mop shutdown",
                Example = """
                /mop shutdown

                Broadcast:
                /mopbr /mop shutdown
                """,
                Notes = """
                * This is a plugin command (works only on local clients)
                Closes the game client.
                """
            });

        r.Add("killxivlauncher", _ => XivLauncherManager.KillXivLauncher())
            .WithUsage("/mop killxivlauncher")
            .Doc(MopActionSubCategory.Settings, "Kills the running XIVLauncher processes.");

        r.Add("remote", ctx => {
            switch (ctx[1].ToLowerInvariant()) {
                case "connect": _config.RemoteControlClientEnabled = true; break;
                case "disconnect": _config.RemoteControlClientEnabled = false; break;
                default: ctx.Fail(); return;
            }
            _remoteControl.Value.RefreshClient();
        })
            .Requires(1)
            .WithUsage("/mop remote <connect|disconnect>")
            .Doc(MopActionSubCategory.Settings, "Connects or disconnects the remote control client.");

        r.Add("plugin")
            .WithUsage("/mop plugin <fixload|checkupdate|update \"InternalName\">")
            .Sub("fixload", _ => FixPluginLoadError(), c => c
                .Doc(new MopAction {
                    Category = MopActionCategory.PluginCommand,
                    SubCategory = MopActionSubCategory.Settings,
                    TextCommand = "/mop plugin fixload",
                    SuggestionCommand = "/mop plugin fixload",
                    Example = """
                    /mop plugin fixload

                    Broadcast:
                    /mopbr /mop plugin fixload
                    """,
                    Notes = """
                    * This is a plugin command (works only on local clients)
                    Resets Dalamud plugins stuck in a load error state (LoadError, UnloadError, DependencyResolutionFailed)
                    so they can be enabled again without restarting the game.
                    """
                }))
            .Sub("checkupdate", _ => DalamudPluginHelper.CheckForUpdates(), c => c
                .Doc(new MopAction {
                    Category = MopActionCategory.PluginCommand,
                    SubCategory = MopActionSubCategory.Settings,
                    TextCommand = "/mop plugin checkupdate",
                    SuggestionCommand = "/mop plugin checkupdate",
                    Example = """
                    /mop plugin checkupdate

                    Broadcast:
                    /mopbr /mop plugin checkupdate
                    """,
                    Notes = """
                    * This is a plugin command (works only on local clients)
                    Reloads the Dalamud plugin repositories and checks for plugin updates,
                    same as opening the Dalamud plugin installer.
                    """
                }))
            .Sub("update", ctx => DalamudPluginHelper.UpdatePlugin(ctx[2]), c => c
                .Requires(1)
                .Doc(new MopAction {
                    Category = MopActionCategory.PluginCommand,
                    SubCategory = MopActionSubCategory.Settings,
                    TextCommand = "/mop plugin update \"InternalName\"",
                    SuggestionCommand = "/mop plugin update ",
                    Example = """
                    /mop plugin update "MasterOfPuppets"

                    Broadcast:
                    /mopbr /mop plugin update "MasterOfPuppets"
                    """,
                    Notes = """
                    * This is a plugin command (works only on local clients)
                    Updates a Dalamud plugin (matched by internal name or display name) if an update is available,
                    same as the update button in the Dalamud plugin installer. Dev plugins are not updated.
                    """
                }));
    }

    private static void FixPluginLoadError() {
        var fixedCount = DalamudPluginHelper.FixPluginLoadError();
        DalamudApi.ShowNotification(
            fixedCount > 0 ? $"Fixed {fixedCount} plugin(s) with load error" : "No plugins with load error found",
            fixedCount > 0 ? NotificationType.Success : NotificationType.Info,
            5000);
    }
}

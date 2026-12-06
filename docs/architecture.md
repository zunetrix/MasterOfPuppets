# Architecture: Services, Windows and Startup

## Overview

Master of Puppets builds its services with Microsoft.Extensions.DependencyInjection, the same model MidiBard2 uses. Each class receives the services it uses through its constructor. No class receives `Plugin`; the only member of `Plugin` the rest of the code uses is the static `Plugin.Name`.

---

## 1. Startup

1. **`Plugin` constructor**: loads and migrates the configuration, then builds the container with `AddDalamudServices` and `AddMasterOfPuppets` (`Hosting/MopServiceCollectionExtensions.cs`). It does not create any service yet.
2. **`Plugin.LoadAsync` → `CreateServices`**: resolves the services in a fixed order, because some install hooks or subscribe to game events in their constructors. It then registers the IPC handlers and, last, the windows.
3. **Hosted services** (`IHostedService`, started by `PluginHost`):
   * `RemoteControlHost` owns the remote control server, its tunnel and the client.
   * `SessionLifecycle` handles login and logout (login macro, turning off VFX/render on logout), opening the main window on startup, the unseen changelog and auto-login.
4. **Framework tick**: the services that run every frame implement `IFrameworkTickable` and are registered in the order they must run.

On unload, `Plugin.DisposeAsync` stops drawing and game events, stops the hosted services, then disposes the container. The container disposes the services in reverse order of creation. Last, `Plugin.DisposeAsync` waits for a pending configuration save.

---

## 2. Adding a Service

* Register it in `AddMasterOfPuppets`.
* Take its dependencies through the constructor. `[AutoConstruct]` (AutoCtor) generates the constructor from the `readonly` fields that have no initializer. Put any remaining constructor logic in a method marked `[AutoPostConstruct]`.
* When two services call each other, one side takes `Lazy<T>` (enabled by `AddLazyResolution`). Neither side may use the other from its constructor.
* If the service installs hooks or subscribes to events in its constructor, add a `Resolve<T>()` call in `Plugin.CreateServices`, so it is created at load. Otherwise it is created the first time something needs it.
* Stateless game helpers stay static (`GameFunctions`, `GameTargetManager`). Flows that keep state or need cancellation are singletons, so unloading the plugin cancels them. Each game client is a separate process, so both forms give exactly one instance per client.

---

## 3. Adding a Window or Page

Windows and pages are not registered in the container. They are created with `ActivatorUtilities`, which takes their constructor parameters from the container:

| What | Where |
|---|---|
| Window | `RegisterWindow<T>()` in `Plugin.RegisterWindows` (`eager: true` creates it at load) |
| Main window page | `Page<T>()` in `MainMenuRegistry` |
| Settings or Debug tab | `ActivatorUtilities.CreateInstance<T>(services)` in `SettingsWidget` / `DebugWindow` |

A window or widget must have exactly one public constructor, and every parameter must be a registered service (or `IServiceProvider`). The class itself stays `internal`.

---

## 4. Configuration

* `Configuration.Save()` saves in the background. Calls made close together are merged into one write.
* `ConfigSync.Save()` saves and broadcasts the configuration to the other clients. `ConfigSync.ReloadFromDisk()` reloads it from the file (`/mop reloadconfig`).
* The broadcast is debounced: it is sent 250 ms after the last change, or at most 1 s after the first one. A slider can call `ConfigSync.Save()` every frame while it is dragged. The configuration is serialized when it is sent, so the other clients always get the latest values.
* Any other IPC message sends a pending configuration first, so the other clients apply the messages in the order they were sent (for example, `SaveAndRefreshCommands` saves the aliases and then refreshes the commands). On unload, a pending configuration is sent before the IPC stops.

---

## 5. Tests

`MasterOfPuppetsTests/Hosting/MopServiceCollectionTests.cs` builds the container with the Dalamud services stubbed:

* `ContainerValidates`: fails on a dependency cycle, a missing registration or a service without a public constructor.
* `WindowAndWidgetConstructorsResolve`: checks the window and widget constructors described in section 3, which container validation does not see.

The test project is not part of `MasterOfPuppets.slnx`. Build and run it directly:

```text
dotnet build MasterOfPuppetsTests
dotnet test MasterOfPuppetsTests --no-build
```

---

## 6. Relevant Files

* `MasterOfPuppets/Plugin.cs`: container build, service creation order, window registration, unload.
* `MasterOfPuppets/Hosting/MopServiceCollectionExtensions.cs`: all service registrations.
* `MasterOfPuppets/Hosting/SessionLifecycle.cs`: login, logout and startup flow.
* `MasterOfPuppets/RemoteControl/RemoteControlHost.cs`: remote control server, tunnel and client.
* `MasterOfPuppets/Ui/Windows/MainWindow/MainMenuRegistry.cs`: main window pages.
* `MasterOfPuppets/Ui/UiNavigator.cs`: opens windows for services that must not depend on window classes.

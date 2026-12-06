using System;
using System.Runtime.CompilerServices;

using Dalamud.Interface;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

using MasterOfPuppets;
using MasterOfPuppets.Hosting;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

using Xunit;

namespace MasterOfPuppetsTests.Hosting;

public class MopServiceCollectionTests {
    /// <summary>
    /// Builds the container the way the plugin does, with the Dalamud services stubbed (never created):
    /// validation fails on a dependency cycle, a missing registration or a type without a public constructor.
    /// Transition factories that still take <see cref="Plugin"/> are not invoked by validation.
    /// </summary>
    [Fact]
    public void ContainerValidates() {
        var services = CreateServices();

        Should.NotThrow(() => {
            using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });
        });
    }

    private static ServiceCollection CreateServices() {
        var services = new ServiceCollection();
        AddStub<IDalamudPluginInterface>(services);
        AddStub<IUiBuilder>(services);
        AddStub<IPluginLog>(services);
        AddStub<IFramework>(services);
        AddStub<IClientState>(services);
        AddStub<IPlayerState>(services);
        AddStub<IObjectTable>(services);
        AddStub<IPartyList>(services);
        AddStub<ICondition>(services);
        AddStub<IChatGui>(services);
        AddStub<ICommandManager>(services);
        AddStub<IDataManager>(services);
        AddStub<IGameGui>(services);
        AddStub<ITextureProvider>(services);
        AddStub<IGameInteropProvider>(services);
        AddStub<ISigScanner>(services);
        AddStub<IKeyState>(services);
        AddStub<IToastGui>(services);
        AddStub<INotificationManager>(services);

        // Their constructors read Dalamud; validation never uses the instances
        services.AddMasterOfPuppets(
            (Configuration)RuntimeHelpers.GetUninitializedObject(typeof(Configuration)),
            (Plugin)RuntimeHelpers.GetUninitializedObject(typeof(Plugin)));
        return services;
    }

    private static void AddStub<T>(IServiceCollection services) where T : class
        => services.AddSingleton<T>(_ => throw new InvalidOperationException($"{typeof(T).Name} is a stub"));
}

using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

using MasterOfPuppets;
using MasterOfPuppets.Hosting;

using Microsoft.Extensions.DependencyInjection;

using Shouldly;

using Xunit;

using ZuneCommon.Ui;

namespace MasterOfPuppetsTests.Hosting;

public class MopServiceCollectionTests {
    /// <summary>
    /// Builds the container the way the plugin does, with the Dalamud services stubbed (never created):
    /// validation fails on a dependency cycle, a missing registration or a type without a public constructor.
    /// </summary>
    [Fact]
    public void ContainerValidates() {
        var services = CreateServices();

        Should.NotThrow(() => {
            using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });
        });
    }

    /// <summary>
    /// Windows and widgets are created with ActivatorUtilities on first use, which validation does not see:
    /// every parameter of their public constructor must be a registered service.
    /// </summary>
    [Fact]
    public void WindowAndWidgetConstructorsResolve() {
        using var provider = CreateServices().BuildServiceProvider();
        var isService = provider.GetRequiredService<IServiceProviderIsService>();

        var types = typeof(Plugin).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && (typeof(Window).IsAssignableFrom(t) || typeof(Widget).IsAssignableFrom(t)))
            .ToList();
        types.ShouldNotBeEmpty();

        var missing = (
            from type in types
            let ctors = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
            from problem in ctors.Length == 1
                ? ctors[0].GetParameters()
                    .Where(p => p.ParameterType != typeof(IServiceProvider) && !isService.IsService(p.ParameterType))
                    .Select(p => $"{type.Name}({p.ParameterType.Name} {p.Name})")
                : [$"{type.Name}: {ctors.Length} public constructors"]
            select problem).ToList();

        missing.ShouldBeEmpty();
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

        // Its constructor reads Dalamud; validation never uses the instance
        services.AddMasterOfPuppets((Configuration)RuntimeHelpers.GetUninitializedObject(typeof(Configuration)));
        return services;
    }

    private static void AddStub<T>(IServiceCollection services) where T : class
        => services.AddSingleton<T>(_ => throw new InvalidOperationException($"{typeof(T).Name} is a stub"));
}

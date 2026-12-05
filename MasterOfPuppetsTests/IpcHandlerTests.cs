using System;
using System.Linq;
using System.Reflection;

using Xunit;

using ZuneCommon.Ipc;

namespace MasterOfPuppetsTests;

public class IpcHandlerTests {
    private const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    private static readonly Assembly PluginAssembly = typeof(MasterOfPuppets.Plugin).Assembly;

    private static object?[] HandledTypes(Type type) =>
        type.GetMethods(Instance)
            .Select(m => m.GetCustomAttribute<IpcHandleAttribute>()?.MessageType)
            .Where(t => t != null)
            .ToArray();

    [Fact]
    public void EveryMessageTypeHasAtMostOneHandler() {
        // The bus keeps the last handler registered for a type, so a duplicate would silently replace one.
        var duplicates = PluginAssembly.GetTypes()
            .Where(t => typeof(IIpcHandler).IsAssignableFrom(t) && t is { IsClass: true, IsAbstract: false })
            .SelectMany(t => HandledTypes(t).Select(type => (Handler: t.Name, Type: type)))
            .GroupBy(h => h.Type)
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(h => h.Handler))}")
            .ToList();

        Assert.Empty(duplicates);
    }

    [Fact]
    public void NoHandlerIsLeftOnIpcProvider() {
        var provider = PluginAssembly.GetType("MasterOfPuppets.Ipc.IpcProvider", throwOnError: true)!;

        Assert.Empty(HandledTypes(provider));
    }
}

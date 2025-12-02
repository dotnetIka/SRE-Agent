using AgentHost.Invocation;
using AgentHost.Plugins;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AgentHost.Services;

public sealed class KernelFactory
{
    private readonly IServiceProvider _serviceProvider;

    public KernelFactory(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public Kernel CreateKernel()
    {
        var builder = Kernel.CreateBuilder();
        builder.Services.AddSingleton(_serviceProvider.GetRequiredService<IChatCompletionService>());
        builder.Services.AddSingleton(_serviceProvider.GetRequiredService<SystemOpsPlugin>());
        builder.Services.AddSingleton(_serviceProvider.GetRequiredService<IFunctionInvocationFilter>());

        builder.Plugins.AddFromObject(_serviceProvider.GetRequiredService<SystemOpsPlugin>());

        var kernel = builder.Build();
        kernel.FunctionInvocationFilters.Add(_serviceProvider.GetRequiredService<IFunctionInvocationFilter>());
        return kernel;
    }
}


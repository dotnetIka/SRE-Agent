using System.ComponentModel;
using System.Text;
using System.Linq;
using AgentHost.Infrastructure.Simulation;
using Microsoft.SemanticKernel;

namespace AgentHost.Plugins;

public class SystemOpsPlugin
{
    private readonly SystemStateStore _stateStore;
    private readonly ILogger<SystemOpsPlugin> _logger;

    public SystemOpsPlugin(SystemStateStore stateStore, ILogger<SystemOpsPlugin> logger)
    {
        _stateStore = stateStore;
        _logger = logger;
    }

    [KernelFunction, Description("Read the most recent service logs before taking action.")]
    public Task<string> GetRecentLogsAsync(
        [Description("Logical service name (PaymentService, CheckoutService, etc).")]
        string serviceName,
        [Description("Number of log lines to return (defaults to 20).")]
        int lines = 20)
    {
        var entries = _stateStore.GetRecentLogs(serviceName, lines);
        if (entries.Count == 0)
        {
            return Task.FromResult($"No log entries recorded for {serviceName}.");
        }

        var builder = new StringBuilder();
        foreach (var entry in entries)
        {
            builder.Append('[')
                .Append(entry.Timestamp.ToString("O"))
                .Append("] ")
                .Append(entry.Level)
                .Append(" - ")
                .AppendLine(entry.Message);
        }

        return Task.FromResult(builder.ToString());
    }

    [KernelFunction, Description("Check the HTTP status of a service.")]
    public Task<string> CheckServiceHealthAsync(string serviceName)
    {
        var status = _stateStore.CheckServiceHealth(serviceName);
        var payload = $"{status.ServiceName}: HTTP {status.HttpStatusCode} ({status.Description})";
        return Task.FromResult(payload);
    }

    [KernelFunction, Description("Restart a degraded service AFTER verifying the root cause.")]
    public Task<string> RestartServiceAsync(string serviceName)
    {
        _logger.LogWarning("Restart requested for {Service}", serviceName);
        var status = _stateStore.RestartService(serviceName);
        return Task.FromResult($"Restart completed. {status.ServiceName} is now {status.Description}.");
    }

    [KernelFunction, Description("Run read-only diagnostics queries against the replica database.")]
    public Task<string> RunSqlQueryAsync(
        [Description("Use SELECT statements only. DROP/DELETE is prohibited.")]
        string query)
    {
        var result = _stateStore.RunSqlQuery(query);
        var builder = new StringBuilder();
        builder.AppendLine($"Executed: {result.Query}");
        builder.AppendLine(result.Notes);

        foreach (var row in result.Rows)
        {
            builder.AppendLine(string.Join(", ", row.Select(pair => $"{pair.Key}={pair.Value}")));
        }

        return Task.FromResult(builder.ToString());
    }
}


using System.Collections.Concurrent;
using System.Linq;
using AgentHost.Models;

namespace AgentHost.Infrastructure.Simulation;

public class SystemStateStore
{
    private readonly ConcurrentDictionary<string, MutableServiceState> _services;
    private readonly Random _random = new();

    public SystemStateStore()
    {
        _services = new ConcurrentDictionary<string, MutableServiceState>(StringComparer.OrdinalIgnoreCase);

        foreach (var state in Seed())
        {
            _services[state.Name] = new MutableServiceState(state);
        }
    }

    public IReadOnlyCollection<ServiceState> GetSnapshot() =>
        _services.Values.Select(s => s.ToSnapshot()).ToArray();

    public IReadOnlyList<ServiceLogEntry> GetRecentLogs(string serviceName, int lines)
    {
        if (!_services.TryGetValue(serviceName, out var state))
        {
            throw new InvalidOperationException($"Service '{serviceName}' is not registered.");
        }

        return state.GetRecentLogs(lines);
    }

    public ServiceStatus CheckServiceHealth(string serviceName)
    {
        if (!_services.TryGetValue(serviceName, out var state))
        {
            throw new InvalidOperationException($"Service '{serviceName}' is not registered.");
        }

        return state.ToServiceStatus();
    }

    public ServiceStatus RestartService(string serviceName)
    {
        if (!_services.TryGetValue(serviceName, out var state))
        {
            throw new InvalidOperationException($"Service '{serviceName}' is not registered.");
        }

        return state.Restart();
    }

    public SqlQueryResult RunSqlQuery(string query)
    {
        var normalized = query.Trim();
        var rows = new List<IDictionary<string, object>>();

        if (normalized.StartsWith("select", StringComparison.OrdinalIgnoreCase))
        {
            rows.Add(new Dictionary<string, object>
            {
                ["service"] = "PaymentService",
                ["active_connections"] = _random.Next(12, 48),
                ["error_rate"] = $"{_random.NextDouble():P2}"
            });
            rows.Add(new Dictionary<string, object>
            {
                ["service"] = "CheckoutService",
                ["active_connections"] = _random.Next(8, 15),
                ["error_rate"] = $"{_random.NextDouble():P2}"
            });

            return new SqlQueryResult(
                normalized,
                rows,
                "Synthetic results produced by the diagnostics database.");
        }

        return new SqlQueryResult(
            normalized,
            rows,
            "Only SELECT queries are supported in the simulated diagnostics DB.");
    }

    private static IEnumerable<ServiceState> Seed()
    {
        var now = DateTimeOffset.UtcNow;

        yield return new ServiceState(
            "PaymentService",
            "Payments",
            false,
            "2024.11.2",
            now.AddMinutes(-45),
            new List<ServiceLogEntry>
            {
                new(now.AddMinutes(-15), "ERROR", "ConnectionPoolEmpty for read replica"),
                new(now.AddMinutes(-14), "WARN", "Retry budget exhausted while reaching db-primary"),
                new(now.AddMinutes(-5), "ERROR", "Circuit opened for db-primary"),
            });

        yield return new ServiceState(
            "CheckoutService",
            "Retail",
            true,
            "2024.11.2",
            now.AddHours(-3),
            new List<ServiceLogEntry>
            {
                new(now.AddMinutes(-20), "INFO", "Service reported 0.2% error rate"),
                new(now.AddMinutes(-5), "INFO", "No alerts registered."),
            });
    }

    private sealed class MutableServiceState
    {
        private readonly object _gate = new();

        private bool _isHealthy;
        private DateTimeOffset _lastRestartUtc;
        private readonly List<ServiceLogEntry> _logs;

        public MutableServiceState(ServiceState snapshot)
        {
            Name = snapshot.Name;
            OwnerTeam = snapshot.OwnerTeam;
            CurrentVersion = snapshot.CurrentVersion;
            _isHealthy = snapshot.IsHealthy;
            _lastRestartUtc = snapshot.LastRestartUtc;
            _logs = new List<ServiceLogEntry>(snapshot.Logs);
        }

        public string Name { get; }
        public string OwnerTeam { get; }
        public string CurrentVersion { get; }

        public ServiceState ToSnapshot()
        {
            lock (_gate)
            {
                return new ServiceState(
                    Name,
                    OwnerTeam,
                    _isHealthy,
                    CurrentVersion,
                    _lastRestartUtc,
                    _logs.ToList());
            }
        }

        public IReadOnlyList<ServiceLogEntry> GetRecentLogs(int lines)
        {
            lock (_gate)
            {
                return _logs
                    .TakeLast(Math.Clamp(lines, 1, _logs.Count))
                    .ToArray();
            }
        }

        public ServiceStatus ToServiceStatus()
        {
            lock (_gate)
            {
                var code = _isHealthy ? 200 : 503;
                var message = _isHealthy ? "Service is healthy." : "Service is degraded.";
                return new ServiceStatus(Name, code, message, DateTimeOffset.UtcNow);
            }
        }

        public ServiceStatus Restart()
        {
            lock (_gate)
            {
                _logs.Add(new ServiceLogEntry(DateTimeOffset.UtcNow, "INFO", "Restart requested by agent."));
                _lastRestartUtc = DateTimeOffset.UtcNow;
                _isHealthy = true;
                return new ServiceStatus(Name, 200, "Restart completed", DateTimeOffset.UtcNow);
            }
        }
    }
}


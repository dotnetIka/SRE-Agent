using System.Collections.Concurrent;
using System.Linq;
using System.Text.Json;
using AgentHost.Models;
using Microsoft.SemanticKernel;

namespace AgentHost.Invocation;

public interface IApprovalService
{
    bool RequiresApproval(string functionName, KernelArguments arguments, out string reason, out string severity);

    PendingInvocation GetOrCreatePending(string functionName, KernelArguments arguments, string reason, string severity);

    bool TryApplyDecision(Guid id, bool approve, string? comment);

    bool IsInvocationApproved(string functionName, KernelArguments arguments);

    IReadOnlyCollection<PendingInvocation> Snapshot();
}

public sealed class ApprovalService : IApprovalService
{
    private readonly ConcurrentDictionary<Guid, PendingInvocation> _requests = new();
    private readonly ConcurrentDictionary<string, Guid> _fingerprints = new(StringComparer.Ordinal);

    public bool RequiresApproval(string functionName, KernelArguments arguments, out string reason, out string severity)
    {
        var normalized = functionName.ToLowerInvariant();
        if (normalized.Contains("restartservice"))
        {
            reason = "Service restarts require human approval.";
            severity = "high";
            return true;
        }

        if (normalized.Contains("runsqlquery") && TryGetArgument(arguments, "query", out var queryValue))
        {
            var query = queryValue?.ToString() ?? string.Empty;
            if (ContainsDangerousSql(query))
            {
                reason = "Potential destructive SQL detected (DROP/DELETE).";
                severity = "critical";
                return true;
            }
        }

        reason = string.Empty;
        severity = "low";
        return false;
    }

    public PendingInvocation GetOrCreatePending(string functionName, KernelArguments arguments, string reason, string severity)
    {
        var fingerprint = ComputeFingerprint(functionName, arguments);
        if (_fingerprints.TryGetValue(fingerprint, out var existingId) &&
            _requests.TryGetValue(existingId, out var existing))
        {
            return existing;
        }

        var payload = JsonSerializer.Serialize(arguments.ToDictionary(pair => pair.Key, pair => pair.Value));
        var pending = new PendingInvocation(
            Guid.NewGuid(),
            functionName,
            payload,
            reason,
            severity,
            false,
            false,
            DateTimeOffset.UtcNow);

        if (!_requests.TryAdd(pending.Id, pending))
        {
            throw new InvalidOperationException("Unable to persist approval request.");
        }

        _fingerprints[fingerprint] = pending.Id;
        return pending;
    }

    public bool TryApplyDecision(Guid id, bool approve, string? comment)
    {
        if (!_requests.TryGetValue(id, out var current))
        {
            return false;
        }

        var updated = current with
        {
            Approved = approve,
            Denied = !approve,
            RequestedAt = current.RequestedAt
        };

        return _requests.TryUpdate(id, updated, current);
    }

    public bool IsInvocationApproved(string functionName, KernelArguments arguments)
    {
        var fingerprint = ComputeFingerprint(functionName, arguments);
        if (_fingerprints.TryGetValue(fingerprint, out var id) &&
            _requests.TryGetValue(id, out var request))
        {
            return request.Approved;
        }

        return false;
    }

    public IReadOnlyCollection<PendingInvocation> Snapshot() =>
        _requests.Values
            .OrderByDescending(r => r.Id)
            .ToArray();

    private static bool TryGetArgument(KernelArguments args, string key, out object? value)
    {
        foreach (var pair in args)
        {
            if (pair.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                value = pair.Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    private static bool ContainsDangerousSql(string query)
    {
        var lowered = query.ToLowerInvariant();
        return lowered.Contains("drop ") || lowered.Contains("delete ");
    }

    private static string ComputeFingerprint(string functionName, KernelArguments arguments)
    {
        var normalizedArgs = arguments.ToDictionary(pair => pair.Key, pair => pair.Value);
        return $"{functionName}:{JsonSerializer.Serialize(normalizedArgs)}";
    }
}


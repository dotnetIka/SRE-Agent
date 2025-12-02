using AgentHost.Models;

namespace AgentHost.Invocation;

public sealed class ApprovalRequiredException : Exception
{
    public ApprovalRequiredException(PendingInvocation pending)
        : base($"Approval required before invoking {pending.FunctionName}.")
    {
        Pending = pending;
    }

    public PendingInvocation Pending { get; }
}


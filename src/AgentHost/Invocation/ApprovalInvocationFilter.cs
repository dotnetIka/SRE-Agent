using Microsoft.SemanticKernel;

namespace AgentHost.Invocation;

public sealed class ApprovalInvocationFilter : IFunctionInvocationFilter
{
    private readonly IApprovalService _approvalService;
    private readonly ILogger<ApprovalInvocationFilter> _logger;

    public ApprovalInvocationFilter(IApprovalService approvalService, ILogger<ApprovalInvocationFilter> logger)
    {
        _approvalService = approvalService;
        _logger = logger;
    }

    public async Task OnFunctionInvocationAsync(FunctionInvocationContext context, Func<FunctionInvocationContext, Task> next)
    {
        if (!_approvalService.RequiresApproval(context.Function.Name, context.Arguments, out var reason, out var severity))
        {
            await next(context);
            return;
        }

        if (_approvalService.IsInvocationApproved(context.Function.Name, context.Arguments))
        {
            _logger.LogInformation("Invocation {Function} approved previously. Proceeding.", context.Function.Name);
            await next(context);
            return;
        }

        var pending = _approvalService.GetOrCreatePending(context.Function.Name, context.Arguments, reason, severity);
        _logger.LogWarning("Blocking execution of {Function}. Awaiting approval {ApprovalId}", context.Function.Name, pending.Id);
        throw new ApprovalRequiredException(pending);
    }
}


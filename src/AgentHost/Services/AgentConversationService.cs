using System.Collections.Concurrent;
using System.Linq;
using System.Text;
using AgentHost.Invocation;
using AgentHost.Models;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.OpenAI;
using Microsoft.SemanticKernel;

namespace AgentHost.Services;

public sealed class AgentConversationService
{
    private readonly KernelFactory _kernelFactory;
    private readonly IChatCompletionService _chatCompletion;
    private readonly IApprovalService _approvalService;
    private readonly ConcurrentDictionary<Guid, AgentSession> _sessions = new();

    private readonly PromptExecutionSettings _defaultExecutionSettings = new OpenAIPromptExecutionSettings
    {
        ToolCallBehavior = ToolCallBehavior.AutoInvokeKernelFunctions,
        MaxTokens = 600,
        Temperature = 0.2
    };

    public AgentConversationService(
        KernelFactory kernelFactory,
        IChatCompletionService chatCompletion,
        IApprovalService approvalService)
    {
        _kernelFactory = kernelFactory;
        _chatCompletion = chatCompletion;
        _approvalService = approvalService;
    }

    public Task<AgentRunResponse> StartAsync(AlertSessionRequest request, CancellationToken cancellationToken) =>
        ExecuteAsync(CreateSession(request.MultiAgent), request.Prompt, cancellationToken);

    public async Task<AgentRunResponse> ResumeAsync(Guid sessionId, IReadOnlyList<Guid>? approvals, CancellationToken cancellationToken)
    {
        if (!_sessions.TryGetValue(sessionId, out var session))
        {
            throw new KeyNotFoundException("Session not found.");
        }

        if (approvals is { Count: > 0 })
        {
            foreach (var approvalId in approvals)
            {
                _approvalService.TryApplyDecision(approvalId, approve: true, comment: "Approved via API");
            }
        }

        return await ExecuteAsync(session, "Resuming after approval.", cancellationToken);
    }

    public AgentRunResponse GetSession(Guid sessionId)
    {
        if (!_sessions.TryGetValue(sessionId, out var session))
        {
            throw new KeyNotFoundException("Session not found.");
        }

        return MapResponse(session);
    }

    private AgentSession CreateSession(bool multiAgent)
    {
        var session = new AgentSession(multiAgent);
        _sessions[session.Id] = session;
        return session;
    }

    private async Task<AgentRunResponse> ExecuteAsync(AgentSession session, string userPrompt, CancellationToken cancellationToken)
    {
        session.MarkInProgress();

        if (session.MultiAgent)
        {
            var investigatorCompleted = await RunPhaseAsync(session, AgentProfiles.InvestigatorChannel, AgentProfiles.Investigator, userPrompt, cancellationToken);
            if (!investigatorCompleted)
            {
                return MapResponse(session);
            }

            var summary = session.GetLastAssistantSummary(AgentProfiles.InvestigatorChannel)
                          ?? "Investigator could not determine the root cause.";
            await RunPhaseAsync(
                session,
                AgentProfiles.ExecutorChannel,
                AgentProfiles.Executor,
                $"Investigator findings:\n{summary}\nProduce a remediation plan and take safe action.",
                cancellationToken);
        }
        else
        {
            await RunPhaseAsync(session, AgentProfiles.PrimaryChannel, AgentProfiles.SoloSre, userPrompt, cancellationToken);
        }

        return MapResponse(session);
    }

    private async Task<bool> RunPhaseAsync(
        AgentSession session,
        string channel,
        AgentProfile profile,
        string userPrompt,
        CancellationToken cancellationToken)
    {
        var kernel = _kernelFactory.CreateKernel();
        var history = session.GetHistory(channel);

        if (!history.Any(message => message.Role == AuthorRole.System))
        {
            history.AddSystemMessage(profile.Instructions);
        }

        history.AddUserMessage(userPrompt);

        try
        {
            var responses = await _chatCompletion.GetChatMessageContentsAsync(history, _defaultExecutionSettings, kernel, cancellationToken);

            foreach (var response in responses)
            {
                history.Add(response);
                session.AddMessage(new AgentMessageDto(profile.Name, Flatten(response), DateTimeOffset.UtcNow));
                session.SetLastAssistant(channel, response.Content ?? string.Empty);
            }

            session.MarkCompleted();
            return true;
        }
        catch (ApprovalRequiredException ex)
        {
            session.TrackApproval(ex.Pending.Id);
            session.AddMessage(new AgentMessageDto(profile.Name, $"Awaiting approval for {ex.Pending.FunctionName}.", DateTimeOffset.UtcNow));
            return false;
        }
    }

    private AgentRunResponse MapResponse(AgentSession session)
    {
        var approvals = _approvalService.Snapshot()
            .Where(p => session.IsTrackingApproval(p.Id))
            .Select(p => new PendingInvocationDto(
                p.Id,
                p.FunctionName,
                p.Arguments,
                p.Reason,
                p.Severity,
                p.Approved,
                p.Denied,
                p.RequestedAt))
            .ToArray();

        return new AgentRunResponse(
            session.Id,
            session.Messages.ToArray(),
            approvals,
            session.IsComplete && approvals.All(a => a.Approved || a.Denied));
    }

    private static string Flatten(ChatMessageContent content)
    {
        if (!string.IsNullOrWhiteSpace(content.Content))
        {
            return content.Content!;
        }

        if (content.Items is null || content.Items.Count == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        foreach (var item in content.Items)
        {
            builder.AppendLine(item.ToString());
        }

        return builder.ToString();
    }

    private sealed class AgentSession
    {
        private readonly Dictionary<string, ChatHistory> _histories = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<Guid> _approvalIds = new();

        public AgentSession(bool multiAgent)
        {
            MultiAgent = multiAgent;
            Id = Guid.NewGuid();
        }

        public Guid Id { get; }
        public bool MultiAgent { get; }

        public bool IsComplete { get; private set; }

        public List<AgentMessageDto> Messages { get; } = new();

        private readonly Dictionary<string, string> _lastAssistantByChannel = new(StringComparer.OrdinalIgnoreCase);

        public ChatHistory GetHistory(string channel)
        {
            if (!_histories.TryGetValue(channel, out var history))
            {
                history = new ChatHistory();
                _histories[channel] = history;
            }

            return history;
        }

        public void AddMessage(AgentMessageDto message) => Messages.Add(message);

        public void SetLastAssistant(string channel, string content) => _lastAssistantByChannel[channel] = content;

        public string? GetLastAssistantSummary(string channel) =>
            _lastAssistantByChannel.TryGetValue(channel, out var content) ? content : null;

        public void TrackApproval(Guid id) => _approvalIds.Add(id);

        public bool IsTrackingApproval(Guid id) => _approvalIds.Contains(id);

        public void MarkCompleted() => IsComplete = true;

        public void MarkInProgress() => IsComplete = false;
    }
}


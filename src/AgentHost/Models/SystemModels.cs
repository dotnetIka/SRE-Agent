using System.Text.Json.Serialization;

namespace AgentHost.Models;

public record ServiceLogEntry(
    DateTimeOffset Timestamp,
    string Level,
    string Message);

public record ServiceStatus(
    string ServiceName,
    int HttpStatusCode,
    string Description,
    DateTimeOffset CheckedAt);

public record SqlQueryResult(
    string Query,
    IReadOnlyList<IDictionary<string, object>> Rows,
    string Notes);

public record ServiceState(
    string Name,
    string OwnerTeam,
    bool IsHealthy,
    string CurrentVersion,
    DateTimeOffset LastRestartUtc,
    IList<ServiceLogEntry> Logs);

public record AlertSessionRequest(
    string Prompt,
    bool MultiAgent = false,
    IReadOnlyList<Guid>? ApprovedRequestIds = null);

public record AgentMessageDto(
    string Author,
    string Content,
    DateTimeOffset Timestamp);

public record PendingInvocation(
    Guid Id,
    string FunctionName,
    string Arguments,
    string Reason,
    string Severity,
    bool Approved,
    bool Denied,
    DateTimeOffset RequestedAt);

public record PendingInvocationDto(
    Guid Id,
    string FunctionName,
    string Arguments,
    string Reason,
    string Severity,
    bool Approved,
    bool Denied,
    DateTimeOffset RequestedAt);

public record AgentRunResponse(
    Guid SessionId,
    IReadOnlyList<AgentMessageDto> Messages,
    IReadOnlyList<PendingInvocationDto> PendingApprovals,
    bool Completed);

public record ApprovalDecisionRequest(
    bool Approve,
    string? Comment);

public record ResumeSessionRequest(
    IReadOnlyList<Guid>? ApprovedRequestIds);

public class AiProviderOptions
{
    public const string SectionName = "AI";

    public string Provider { get; set; } = "OpenAI";

    public OpenAiOptions OpenAI { get; set; } = new();

    public OllamaOptions Ollama { get; set; } = new();
}

public class OpenAiOptions
{
    public string Model { get; set; } = "gpt-4o";

    [JsonIgnore]
    public string ApiKey { get; set; } = string.Empty;
}

public class OllamaOptions
{
    public string Endpoint { get; set; } = "http://localhost:11434";

    public string Model { get; set; } = "llama3";
}


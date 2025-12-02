using AgentHost.Infrastructure.Simulation;
using AgentHost.Invocation;
using AgentHost.Models;
using AgentHost.Plugins;
using AgentHost.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using OpenAI.Chat;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<AiProviderOptions>(builder.Configuration.GetSection(AiProviderOptions.SectionName));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddCors(policy =>
{
    policy.AddPolicy("frontend", cors =>
    {
        cors.AllowAnyHeader().AllowAnyMethod().AllowAnyOrigin();
    });
});

builder.Services.AddSingleton<SystemStateStore>();
builder.Services.AddSingleton<SystemOpsPlugin>();
builder.Services.AddSingleton<IApprovalService, ApprovalService>();
builder.Services.AddSingleton<ApprovalInvocationFilter>();
builder.Services.AddSingleton<IFunctionInvocationFilter>(sp => sp.GetRequiredService<ApprovalInvocationFilter>());
builder.Services.AddSingleton<KernelFactory>();
builder.Services.AddSingleton<AgentConversationService>();
builder.Services.AddHttpClient("ollama");

builder.Services.AddSingleton<IChatClient>(sp =>
{
    var options = sp.GetRequiredService<IOptions<AiProviderOptions>>().Value;
    var provider = options.Provider ?? "OpenAI";

    if (provider.Equals("ollama", StringComparison.OrdinalIgnoreCase))
    {
        var httpFactory = sp.GetRequiredService<IHttpClientFactory>();
        var httpClient = httpFactory.CreateClient("ollama");
        httpClient.BaseAddress = new Uri(options.Ollama.Endpoint);
        return new OllamaChatClient(new Uri(options.Ollama.Endpoint), options.Ollama.Model, httpClient);
    }

    var apiKey = string.IsNullOrWhiteSpace(options.OpenAI.ApiKey)
        ? Environment.GetEnvironmentVariable("OPENAI_API_KEY")
        : options.OpenAI.ApiKey;

    if (string.IsNullOrWhiteSpace(apiKey))
    {
        throw new InvalidOperationException("OpenAI API key is missing. Configure AI:OpenAI:ApiKey or OPENAI_API_KEY.");
    }

    var openAiClient = new ChatClient(options.OpenAI.Model, apiKey);
    return openAiClient.AsIChatClient();
});

builder.Services.AddSingleton(sp =>
{
    var client = sp.GetRequiredService<IChatClient>();
    return client.AsChatCompletionService(sp);
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("frontend");
app.UseHttpsRedirection();

app.MapGet("/api/system/status", (SystemStateStore store) =>
{
    var snapshot = store.GetSnapshot();
    return Results.Ok(snapshot);
});

app.MapGet("/api/approvals", (IApprovalService approvals) =>
{
    return Results.Ok(approvals.Snapshot());
});

app.MapPost("/api/approvals/{approvalId:guid}", (Guid approvalId, ApprovalDecisionRequest decision, IApprovalService approvals) =>
{
    var updated = approvals.TryApplyDecision(approvalId, decision.Approve, decision.Comment);
    return updated ? Results.NoContent() : Results.NotFound();
});

app.MapPost("/api/sessions", async (AlertSessionRequest request, AgentConversationService service, CancellationToken ct) =>
{
    var result = await service.StartAsync(request, ct);
    return Results.Ok(result);
});

app.MapPost("/api/sessions/{sessionId:guid}/resume", async (Guid sessionId, ResumeSessionRequest request, AgentConversationService service, CancellationToken ct) =>
{
    var result = await service.ResumeAsync(sessionId, request?.ApprovedRequestIds, ct);
    return Results.Ok(result);
});

app.MapGet("/api/sessions/{sessionId:guid}", (Guid sessionId, AgentConversationService service) =>
{
    var response = service.GetSession(sessionId);
    return Results.Ok(response);
});

app.Run();

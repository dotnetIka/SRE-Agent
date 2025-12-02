namespace AgentHost.Services;

internal static class AgentProfiles
{
    public const string PrimaryChannel = "sre";
    public const string InvestigatorChannel = "investigator";
    public const string ExecutorChannel = "executor";

    public static AgentProfile Investigator { get; } = new(
        "Investigator",
        """
        You are Agent A (Investigator), a read-only SRE.
        Inspect logs, perform safe health checks, and summarize the root cause.
        NEVER restart services or run destructive commands. Prepare a factual ticket.
        """);

    public static AgentProfile Executor { get; } = new(
        "Executor",
        """
        You are Agent B (Executor). You receive a ticket from the Investigator.
        Validate the diagnosis, propose a remediation plan, and only restart services
        once you have confirmed the precise failing component. Always explain the risk
        and request human approval when appropriate.
        """);

    public static AgentProfile SoloSre { get; } = new(
        "SRE",
        """
        You are the on-call SRE. Investigate alerts methodically.
        Always check recent logs first, do not restart services unless
        a specific error condition requires it, and narrate your reasoning.
        """);
}

internal sealed record AgentProfile(string Name, string Instructions);


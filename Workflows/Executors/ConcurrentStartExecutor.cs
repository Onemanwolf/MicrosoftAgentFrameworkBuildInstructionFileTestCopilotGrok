using System;
using System.Threading.Tasks;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Agents.AI.Workflows.Reflection;
using Microsoft.Extensions.AI;

namespace ConcurrentAgentResearch.Workflows.Executors;

/// <summary>
/// Executor that distributes user queries to concurrent research agents (fan-out pattern)
/// Follows official Microsoft Agent Framework pattern
/// CRITICAL: Must implement IMessageHandler<TurnToken> to trigger AI model invocation!
/// </summary>
internal sealed class ConcurrentStartExecutor() :
    ReflectingExecutor<ConcurrentStartExecutor>("ConcurrentStartExecutor"),
    IMessageHandler<string>,
    IMessageHandler<TurnToken>  // CRITICAL: Without this, agents will NOT invoke the AI model!
{
    /// <summary>
    /// Configure catch-all route for framework messages (PortableValue, etc.)
    /// MANDATORY: Prevents unhandled message errors
    /// </summary>
    protected override RouteBuilder ConfigureRoutes(RouteBuilder routeBuilder)
    {
        base.ConfigureRoutes(routeBuilder);

        // Catch-all handler for PortableValue and other framework messages
        return routeBuilder.AddCatchAll(async (message, context) =>
        {
            Console.WriteLine($"[ConcurrentStartExecutor] Catch-all received: {message?.GetType().Name ?? "null"}");
            await Task.CompletedTask;
        });
    }

    /// <summary>
    /// Handles initial user query and forwards to all agents
    /// </summary>
    public async ValueTask HandleAsync(string message, IWorkflowContext context)
    {
        Console.WriteLine($"[ConcurrentStartExecutor] Distributing query to agents: '{message}'");

        // Convert string to ChatMessage and send to all downstream agents
        await context.SendMessageAsync(new ChatMessage(ChatRole.User, message));
    }

    /// <summary>
    /// CRITICAL: Handles TurnToken to trigger AI model invocation
    /// Without this handler, agents receive messages but never invoke the LLM!
    /// </summary>
    public async ValueTask HandleAsync(TurnToken turnToken, IWorkflowContext context)
    {
        Console.WriteLine($"[ConcurrentStartExecutor] Forwarding TurnToken to agents");

        // Forward TurnToken to all agents - this triggers AI processing
        await context.SendMessageAsync(turnToken);
    }
}
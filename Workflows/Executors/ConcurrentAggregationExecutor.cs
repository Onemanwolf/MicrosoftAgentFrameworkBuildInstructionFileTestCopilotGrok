using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Agents.AI.Workflows.Reflection;
using Microsoft.Extensions.AI;

namespace ConcurrentAgentResearch.Workflows.Executors;

/// <summary>
/// Executor that aggregates results from concurrent research agents (fan-in pattern)
/// Follows official Microsoft Agent Framework pattern
/// CRITICAL: Must filter for text-only messages to avoid intermediate events
/// IMPORTANT: Outputs result even if only one agent completes successfully
/// </summary>
internal sealed class ConcurrentAggregationExecutor() :
    ReflectingExecutor<ConcurrentAggregationExecutor>("ConcurrentAggregationExecutor"),
    IMessageHandler<ChatMessage>
{
    private readonly List<ChatMessage> _messages = [];
    private bool _hasOutputted = false;
    private int _totalMessagesReceived = 0;
    private int _expectedAgentCount = 2; // Default to 2 agents
    private const int MAX_WAIT_MESSAGES = 6; // Output after 6 messages if we have at least 1 response

    /// <summary>
    /// Set the expected number of agents for dynamic agent count support
    /// </summary>
    public void SetExpectedAgentCount(int count)
    {
        _expectedAgentCount = count;
    }

    protected override RouteBuilder ConfigureRoutes(RouteBuilder routeBuilder)
    {
        base.ConfigureRoutes(routeBuilder);
        // Catch-all handler for PortableValue and other framework messages
        return routeBuilder.AddCatchAll(async (message, context) =>
        {
            Console.WriteLine($"[ConcurrentAggregationExecutor] Catch-all received: {message?.GetType().Name ?? "null"}");
            await Task.CompletedTask;
        });
    }

    /// <summary>
    /// Handles incoming messages from the agents and aggregates their responses.
    /// CRITICAL: Only collects messages with actual text content.
    /// IMPORTANT: Outputs result if both agents complete OR after MAX_WAIT_MESSAGES if at least one completes.
    /// </summary>
    public async ValueTask HandleAsync(ChatMessage message, IWorkflowContext context)
    {
        // Prevent multiple outputs
        if (_hasOutputted) return;

        _totalMessagesReceived++;
        Console.WriteLine($"[ConcurrentAggregationExecutor] Received from: {message.AuthorName} (total messages: {_totalMessagesReceived})");

        // CRITICAL: Only collect messages with actual text content
        // Skip intermediate messages (FunctionCallContent, FunctionResultContent)
        if (!string.IsNullOrEmpty(message.Text))
        {
            Console.WriteLine($"[ConcurrentAggregationExecutor] Message has text ({message.Text.Length} chars), collecting");
            _messages.Add(message);
        }
        else
        {
            Console.WriteLine($"[ConcurrentAggregationExecutor] Skipping intermediate message (no text)");
        }

        // Determine if we should output
        bool shouldOutput = false;
        string reason = "";

        if (_messages.Count == _expectedAgentCount)
        {
            // Ideal case: all agents completed
            shouldOutput = true;
            reason = $"All {_expectedAgentCount} agents completed";
        }
        else if (_messages.Count >= 1 && _totalMessagesReceived >= MAX_WAIT_MESSAGES)
        {
            // Fallback: waited long enough, output with what we have
            shouldOutput = true;
            reason = $"Timeout waiting for all agents ({_messages.Count}/{_expectedAgentCount} agent(s) completed)";
        }

        if (shouldOutput)
        {
            _hasOutputted = true;
            Console.WriteLine($"[ConcurrentAggregationExecutor] {reason}. Aggregating...");

            if (_messages.Count == 0)
            {
                Console.WriteLine($"[ConcurrentAggregationExecutor] No text responses received from any agent");
                await context.YieldOutputAsync($"No research results available. All {_expectedAgentCount} agents failed to generate responses.");
                return;
            }

            // Combine results from available researchers
            var formatted = string.Join(
                Environment.NewLine + Environment.NewLine + "---" + Environment.NewLine + Environment.NewLine,
                _messages.Select(m => $"**{m.AuthorName}**:{Environment.NewLine}{m.Text}")
            );

            var header = _messages.Count == _expectedAgentCount
                ? $"Research findings from all {_expectedAgentCount} agents:"
                : $"Research findings from {_messages.Count}/{_expectedAgentCount} agent(s) ({_expectedAgentCount - _messages.Count} failed):";

            var finalOutput = $"{header}{Environment.NewLine}{Environment.NewLine}{formatted}";

            Console.WriteLine($"[ConcurrentAggregationExecutor] Outputting aggregated result ({finalOutput.Length} chars)");
            await context.YieldOutputAsync(finalOutput);
        }
    }
}
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;
using OpenAI;
using ConcurrentAgentResearch.Workflows.Executors;
using ConcurrentAgentResearch.Tools;

namespace ConcurrentAgentResearch.Workflows;

/// <summary>
/// Multi-agent research workflow using Microsoft Agent Framework
/// Orchestrates concurrent research agents to gather comprehensive information
/// </summary>
public class ResearchWorkflow
{
    private readonly IChatClient _chatClient;
    private readonly AIFunction[] _tools;
    private readonly int _agentCount;
    private readonly List<ChatMessage> _conversationHistory = new();

    public ResearchWorkflow(OpenAIClient openAIClient, AIFunction[] tools, string modelName = "gpt-4o-mini", float temperature = 0.5f, int agentCount = 2)
    {
        Console.WriteLine("[ResearchWorkflow] Initializing multi-agent research system...\n");

        _agentCount = agentCount;

        // Create chat client with temperature setting
        // Temperature: Lower values (0.0-0.3) for more focused/deterministic responses
        // Temperature: Higher values (0.7-1.0) for more creative/varied responses
        var chatClient = openAIClient.GetChatClient(modelName);

        // Configure chat options with temperature
        var options = new ChatOptions
        {
            Temperature = temperature
        };

        _chatClient = chatClient.AsIChatClient();
        _tools = tools;

        Console.WriteLine($"[ResearchWorkflow] ✓ Chat client initialized ({modelName}, temp={temperature}, agents={agentCount})");
        Console.WriteLine($"[ResearchWorkflow] ✓ {tools?.Length ?? 0} tool(s) configured\n");
    }

    /// <summary>
    /// Build conversation context prompt from history
    /// </summary>
    private string BuildContextPrompt()
    {
        if (_conversationHistory.Count == 0)
        {
            return string.Empty;
        }

        var contextBuilder = new System.Text.StringBuilder();
        contextBuilder.AppendLine("CONVERSATION HISTORY (for context):");
        contextBuilder.AppendLine("Use this to understand what the user might be referring to:");
        contextBuilder.AppendLine();

        // Show last 3 exchanges (6 messages max) to keep context focused
        var recentHistory = _conversationHistory.TakeLast(6).ToList();
        foreach (var msg in recentHistory)
        {
            var role = msg.Role.ToString();
            var content = msg.Text?.Length > 200 ? msg.Text.Substring(0, 200) + "..." : msg.Text;
            contextBuilder.AppendLine($"[{role}]: {content}");
        }

        contextBuilder.AppendLine();
        return contextBuilder.ToString();
    }

    /// <summary>
    /// Build a new workflow instance (required for each execution)
    /// MANDATORY: Uses official Microsoft Agent Framework WorkflowBuilder pattern
    /// </summary>
    private Workflow BuildWorkflow()
    {
        // Create agent-specific tools with logging
        // Both agents use Brave Search MCP (same tool, different search strategies)
        var primaryTools = new AIFunction[]
        {
            AIFunctionFactory.Create((string query) =>
            {
                Console.WriteLine($"[PrimaryResearcher] Calling WebSearch tool with query: '{query}'");
                return McpResearchTools.WebSearch(query);
            },
            name: "WebSearch",
            description: "Searches the web for current information on any topic using Brave Search via MCP. Returns real, up-to-date search results.")
        };

        var secondaryTools = new AIFunction[]
        {
            AIFunctionFactory.Create((string query) =>
            {
                Console.WriteLine($"[SecondaryResearcher] Calling WebSearch tool with query: '{query}'");
                return McpResearchTools.WebSearch(query);
            },
            name: "WebSearch",
            description: "Searches the web for current information on any topic using Brave Search via MCP. Returns real, up-to-date search results.")
        };

        // Build conversation context prompt from history
        string contextPrompt = BuildContextPrompt();

        // Create 2 search agents with SAME search tool but different search strategies
        // MANDATORY: Use ChatClientAgent from Microsoft Agent Framework
        ChatClientAgent primaryResearcher = new(
            _chatClient,
            name: "PrimaryResearcher",
            instructions: $@"You are a research analyst. You MUST use the WebSearch tool for every query.

{contextPrompt}

MANDATORY 2-STEP PROCESS (NO EXCEPTIONS):
Step 1: Call WebSearch tool with the user's query (REQUIRED - do this first, always)
Step 2: Write a text response based on the search results (REQUIRED - do this second, always)

CRITICAL RULES:
- NEVER skip Step 1 - you MUST call WebSearch first, even for simple questions
- NEVER answer from memory - you MUST search first
- Call WebSearch exactly ONCE
- After getting search results, immediately write 200-400 words
- Include sources from search results
- End with a text response, NOT a tool call
- If conversation history exists, use context to understand what the user is referring to

WORKFLOW EXAMPLE:
User: ""What is the capital of Sweden?""
Step 1: You call WebSearch(""capital of Sweden"") [MANDATORY]
Step 2: You write ""Stockholm is the capital of Sweden. According to [sources from search]..."" [MANDATORY]

REMEMBER: Always search first, then write. No exceptions. Do not answer without searching.",
            tools: primaryTools
        );

        ChatClientAgent secondaryResearcher = new(
            _chatClient,
            name: "SecondaryResearcher",
            instructions: $@"You are a practical implementation expert. You MUST use the WebSearch tool for every query.

{contextPrompt}

MANDATORY 2-STEP PROCESS (NO EXCEPTIONS):
Step 1: Call WebSearch tool with the user's query (REQUIRED - do this first, always)
Step 2: Write a practical, implementation-focused text response (REQUIRED - do this second, always)

CRITICAL RULES:
- NEVER skip Step 1 - you MUST call WebSearch first, even for simple questions
- NEVER answer from memory - you MUST search first
- Call WebSearch exactly ONCE
- Use DIFFERENT search terms than typical (add 'tutorial', 'example', 'guide', 'how to')
- After getting search results, immediately write 200-400 words
- Focus on practical examples, code snippets, and best practices
- End with a text response, NOT a tool call
- If conversation history exists, use context to understand what the user is referring to

WORKFLOW EXAMPLE:
User: ""What is the capital of Sweden?""
Step 1: You call WebSearch(""capital of Sweden tutorial guide"") [MANDATORY]
Step 2: You write practical answer with examples [MANDATORY]

FALLBACK (only if search errors):
If WebSearch returns ""[Search Error]"" or ""[Search Unavailable]"", then answer using your training data and mention search was unavailable.

REMEMBER: Always search first, then write. No exceptions. Do not answer without searching.",
            tools: secondaryTools
        );

        // Create workflow executors following official Microsoft Agent Framework pattern
        var startExecutor = new ConcurrentStartExecutor();
        var aggregationExecutor = new ConcurrentAggregationExecutor();

        // Pass agent count to aggregation executor
        aggregationExecutor.SetExpectedAgentCount(_agentCount);

        // MANDATORY: Build workflow using WorkflowBuilder with fan-out/fan-in pattern
        // Official documentation: https://learn.microsoft.com/en-us/agent-framework/workflows/workflow-builder
        return new WorkflowBuilder(startExecutor)
            .AddFanOutEdge(startExecutor, targets: [primaryResearcher, secondaryResearcher])
            .AddFanInEdge(aggregationExecutor, sources: [primaryResearcher, secondaryResearcher])
            .WithOutputFrom(aggregationExecutor)
            .Build();
    }

    /// <summary>
    /// Execute the research workflow and return the final result
    /// </summary>
    public async Task<string> ExecuteAsync(string userQuery)
    {
        Console.WriteLine($"\n[ResearchWorkflow] Executing concurrent research: '{userQuery}'");

        if (_conversationHistory.Count > 0)
        {
            Console.WriteLine($"[ResearchWorkflow] Session has {_conversationHistory.Count} messages in history");
        }

        // Store user query in conversation history
        _conversationHistory.Add(new ChatMessage(ChatRole.User, userQuery));

        // Build a new workflow for each execution (required by framework)
        var workflow = BuildWorkflow();

        // Execute workflow using StreamAsync (official pattern)
        StreamingRun run = await InProcessExecution.StreamAsync(workflow, userQuery);

        // Send turn token to start processing
        await run.TrySendMessageAsync(new TurnToken(emitEvents: true));

        // Watch for workflow output event
        string? finalResult = null;
        await foreach (WorkflowEvent evt in run.WatchStreamAsync().ConfigureAwait(false))
        {
            if (evt is WorkflowOutputEvent output)
            {
                finalResult = output.Data?.ToString();
                break; // Exit after receiving the final output
            }
        }

        // Store assistant response in conversation history
        if (!string.IsNullOrEmpty(finalResult))
        {
            _conversationHistory.Add(new ChatMessage(ChatRole.Assistant, finalResult));
        }

        Console.WriteLine($"[ResearchWorkflow] ✓ Research complete!\n");

        return finalResult ?? "No result returned";
    }

    /// <summary>
    /// Clear conversation history to start a new session
    /// </summary>
    public void ClearHistory()
    {
        _conversationHistory.Clear();
        Console.WriteLine("[ResearchWorkflow] Conversation history cleared");
    }

    /// <summary>
    /// Get current conversation history count
    /// </summary>
    public int GetHistoryCount() => _conversationHistory.Count;
}
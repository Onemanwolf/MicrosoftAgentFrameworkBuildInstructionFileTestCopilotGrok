using ConcurrentAgentResearch.Workflows;
using ConcurrentAgentResearch.Tools;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.AI;
using OpenAI;

namespace ConcurrentAgentResearch;

/// <summary>
/// Multi-agent research system using Microsoft Agent Framework
/// </summary>
class Program
{
    public static async Task Main(string[] args)
    {
        DisplayWelcomeBanner();

        // Get OpenAI API key
        var apiKey = GetApiKey();
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            Console.WriteLine("Error: OpenAI API key is required.");
            Console.WriteLine("Please set the OPENAI_API_KEY environment variable.");
            return;
        }

        try
        {
            Console.WriteLine("\n[System] Initializing multi-agent research system...");

            // Create OpenAI client
            var openAIClient = new OpenAIClient(apiKey);

            // Create research tools (both agents use Brave Search MCP)
            var tools = new AIFunction[]
            {
                AIFunctionFactory.Create(McpResearchTools.WebSearch)       // Brave Search via MCP
            };

            Console.WriteLine("[System] ✓ Research tools ready");

            // Create research workflow using official Microsoft Agent Framework pattern
            var workflow = new ResearchWorkflow(openAIClient, tools);

            Console.WriteLine("[System] ✓ Research workflow initialized\n");

            // Start chatbot
            await RunChatbotAsync(workflow);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"\n[Error] An error occurred: {ex.Message}");
            if (ex.InnerException != null)
            {
                Console.WriteLine($"[Error] Details: {ex.InnerException.Message}");
            }
        }
        finally
        {
            // Cleanup MCP client on exit
            McpResearchTools.Cleanup();
        }
    }

    static async Task RunChatbotAsync(ResearchWorkflow workflow)
    {
        Console.WriteLine("╔════════════════════════════════════════════════════════════════════════════╗");
        Console.WriteLine("║           MULTI-AGENT RESEARCH CHATBOT WITH SESSION MEMORY                ║");
        Console.WriteLine("╚════════════════════════════════════════════════════════════════════════════╝");
        Console.WriteLine("\nAsk me anything! I'll research using 2 concurrent AI agents.");
        Console.WriteLine("I can remember context from previous questions in this session.\n");
        Console.WriteLine("Commands:");
        Console.WriteLine("  - Type your question to research");
        Console.WriteLine("  - 'clear' or 'reset' - Clear conversation history");
        Console.WriteLine("  - 'history' - Show conversation history count");
        Console.WriteLine("  - 'exit', 'quit', or 'bye' - End the session\n");

        while (true)
        {
            // Get user input
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.Write("\nYou: ");
            Console.ResetColor();

            var userInput = Console.ReadLine();

            if (string.IsNullOrWhiteSpace(userInput))
            {
                continue;
            }

            // Check for session commands
            var normalizedInput = userInput.Trim().ToLowerInvariant();

            if (normalizedInput == "clear" || normalizedInput == "reset")
            {
                workflow.ClearHistory();
                Console.WriteLine("[System] ✓ Conversation history cleared. Starting fresh!\n");
                continue;
            }

            if (normalizedInput == "history")
            {
                var count = workflow.GetHistoryCount();
                Console.WriteLine($"[System] Conversation history: {count} message(s)\n");
                continue;
            }

            // Check for exit commands
            if (IsExitCommand(userInput))
            {
                Console.WriteLine("\n[System] Thank you for using the Multi-Agent Research Chatbot. Goodbye!");
                break;
            }

            try
            {
                // Execute research
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine("\nAssistant:");
                Console.ResetColor();

                var result = await workflow.ExecuteAsync(userInput);
                Console.WriteLine(result);
                Console.WriteLine();
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"\n[Error] Failed to process query: {ex.Message}");
                Console.WriteLine($"[Error] Stack: {ex.StackTrace}");
                Console.ResetColor();
            }
        }
    }

    static void DisplayWelcomeBanner()
    {
        try
        {
            Console.Clear();
        }
        catch (IOException)
        {
            // Console.Clear() fails in non-interactive environments - that's okay
        }

        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine(@"
╔════════════════════════════════════════════════════════════════════════════╗
║                                                                            ║
║        CONCURRENT MULTI-AGENT RESEARCH SYSTEM                              ║
║        Microsoft Agent Framework SDK                                       ║
║                                                                            ║
╚════════════════════════════════════════════════════════════════════════════╝
");
        Console.ResetColor();
        Console.WriteLine("Architecture:");
        Console.WriteLine("  • ResearchStartExecutor        - Fans out queries to agents");
        Console.WriteLine("  • 2 ChatClientAgents           - Concurrent research execution");
        Console.WriteLine("  • ResearchAggregationExecutor  - Fans in and aggregates results");
        Console.WriteLine("  • WorkflowBuilder              - SDK orchestration");
        Console.WriteLine("  • Session Memory               - Maintains context across queries");
        Console.WriteLine();
    }

    static string GetApiKey()
    {
        var configuration = new ConfigurationBuilder()
            .AddEnvironmentVariables()
            .AddUserSecrets<Program>()
            .Build();

        var apiKey = configuration["OPENAI_API_KEY"];

        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            Console.WriteLine("[System] ✓ API key loaded successfully");
            return apiKey;
        }

        Console.WriteLine("\n[System] OpenAI API key not found.");
        Console.Write("[System] Please enter your OpenAI API key: ");

        apiKey = ReadPassword();
        Console.WriteLine();

        return apiKey;
    }

    static string ReadPassword()
    {
        var password = string.Empty;
        ConsoleKey key;

        do
        {
            var keyInfo = Console.ReadKey(intercept: true);
            key = keyInfo.Key;

            if (key == ConsoleKey.Backspace && password.Length > 0)
            {
                password = password[..^1];
                Console.Write("\b \b");
            }
            else if (!char.IsControl(keyInfo.KeyChar))
            {
                password += keyInfo.KeyChar;
                Console.Write("*");
            }
        } while (key != ConsoleKey.Enter);

        return password;
    }

    static bool IsExitCommand(string input)
    {
        var normalizedInput = input.Trim().ToLowerInvariant();
        return normalizedInput == "exit" ||
               normalizedInput == "quit" ||
               normalizedInput == "bye" ||
               normalizedInput == "goodbye";
    }
}
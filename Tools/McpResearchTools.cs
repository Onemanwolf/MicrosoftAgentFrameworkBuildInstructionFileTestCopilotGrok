using System;
using System.ComponentModel;
using System.Threading.Tasks;
using ConcurrentAgentResearch.MCP;

namespace ConcurrentAgentResearch.Tools;

/// <summary>
/// Research tools using MCP (Model Context Protocol) for web search
/// Uses Brave Search MCP server for real web search capabilities
/// </summary>
public static class McpResearchTools
{
    private static BraveSearchMcpClient? _mcpClient;
    private static bool _mcpInitialized = false;
    private static readonly SemaphoreSlim _initLock = new SemaphoreSlim(1, 1);

    /// <summary>
    /// Initializes the MCP client connection to Brave Search server
    /// </summary>
    private static async Task<bool> EnsureMcpClientAsync()
    {
        // Fast path: already initialized
        if (_mcpInitialized && _mcpClient != null)
        {
            return true;
        }

        // Serialize initialization to prevent race conditions
        await _initLock.WaitAsync();
        try
        {
            // Double-check after acquiring lock
            if (_mcpInitialized && _mcpClient != null)
            {
                return true;
            }

            // Only initialize once
            if (_mcpInitialized)
            {
                return _mcpClient != null;
            }

            Console.WriteLine("[McpResearchTools] Initializing MCP client...");
            _mcpClient = new BraveSearchMcpClient();

            var connected = await _mcpClient.ConnectAsync();
            if (!connected)
            {
                Console.WriteLine("[McpResearchTools] Failed to connect to MCP server");
                _mcpClient.Dispose();
                _mcpClient = null;
                _mcpInitialized = true; // Mark as attempted
                return false;
            }

            _mcpInitialized = true;
            Console.WriteLine("[McpResearchTools] ✓ MCP client initialized successfully");
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[McpResearchTools] MCP initialization error: {ex.Message}");
            _mcpClient?.Dispose();
            _mcpClient = null;
            _mcpInitialized = true; // Mark as attempted to prevent infinite retries
            return false;
        }
        finally
        {
            _initLock.Release();
        }
    }

    /// <summary>
    /// Searches the web using Brave Search MCP server with retry logic for rate limits
    /// </summary>
    [Description("Searches the web for current information on any topic using Brave Search via MCP. Returns real, up-to-date search results.")]
    public static async Task<string> WebSearch(
        [Description("The search query (e.g., 'capital of Sweden', 'how to build .NET API')")] string query)
    {
        const int maxRetries = 3;
        const int baseDelayMs = 1000; // 1 second base delay

        try
        {
            // Try to use MCP client first
            if (await EnsureMcpClientAsync())
            {
                for (int attempt = 0; attempt < maxRetries; attempt++)
                {
                    var result = await _mcpClient!.SearchAsync(query);

                    // Check for rate limit error
                    if (result.Contains("Rate limit exceeded") || result.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
                    {
                        if (attempt < maxRetries - 1)
                        {
                            int delayMs = baseDelayMs * (attempt + 1); // Linear backoff: 1s, 2s, 3s
                            Console.WriteLine($"[BraveSearch] Rate limited, retrying in {delayMs}ms (attempt {attempt + 1}/{maxRetries})");
                            await Task.Delay(delayMs);
                            continue;
                        }
                        else
                        {
                            Console.WriteLine($"[BraveSearch] Rate limit exceeded after {maxRetries} attempts");
                            return $"[Search Rate Limited] Web search hit rate limits after {maxRetries} attempts. Please answer the query '{query}' using your training data (knowledge cutoff: January 2025).";
                        }
                    }

                    // Check if result indicates other errors or is suspiciously short
                    if (result.StartsWith("Error:") || result.StartsWith("Search error:") || result.StartsWith("Search failed") || result.Length < 100)
                    {
                        return $"[Search Error] The web search failed or returned insufficient data. Error: {result}\n\nPlease answer the query '{query}' using your training data instead.";
                    }

                    // Success!
                    return result;
                }
            }

            // Fallback if MCP not available
            return $"[Search Unavailable] Web search is not available. Please answer the query '{query}' using your training data (knowledge cutoff: January 2025).";
        }
        catch (Exception ex)
        {
            return $"[Search Error] An unexpected error occurred: {ex.Message}\n\nPlease answer the query '{query}' using your training data instead.";
        }
    }

    /// <summary>
    /// Cleanup method to properly dispose MCP client
    /// </summary>
    public static void Cleanup()
    {
        _mcpClient?.Dispose();
        _mcpClient = null;
        _mcpInitialized = false;
    }
}
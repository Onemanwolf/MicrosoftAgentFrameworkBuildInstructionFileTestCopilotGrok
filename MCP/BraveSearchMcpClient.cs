using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace ConcurrentAgentResearch.MCP;

/// <summary>
/// MCP client for Brave Search using Microsoft .NET SDK for MCP
/// Uses StdioClientTransport to connect to Node.js MCP server
/// </summary>
public class BraveSearchMcpClient : IDisposable
{
    private McpClient? _client;
    private bool _isConnected;
    // Allow 2 concurrent searches for true parallelism
    private static readonly SemaphoreSlim _searchLock = new SemaphoreSlim(2, 2);

    /// <summary>
    /// Connects to the Brave Search MCP server using stdio transport
    /// MANDATORY: Use Microsoft .NET SDK for MCP (ModelContextProtocol NuGet package)
    /// </summary>
    public async Task<bool> ConnectAsync()
    {
        try
        {
            // Load Brave API key from configuration (user secrets first, then environment)
            var configuration = new ConfigurationBuilder()
                .AddUserSecrets<BraveSearchMcpClient>()
                .AddEnvironmentVariables()
                .Build();

            var braveApiKey = configuration["BRAVE_API_KEY"];

            if (string.IsNullOrWhiteSpace(braveApiKey))
            {
                Console.WriteLine("[BraveSearchMCP] Error: BRAVE_API_KEY not set");
                Console.WriteLine("[BraveSearchMCP] Set with: dotnet user-secrets set \"BRAVE_API_KEY\" \"your-key\"");
                return false;
            }

            // CRITICAL: Use StdioClientTransport to connect to MCP server
            // This is the official Microsoft .NET SDK pattern for MCP
            var transport = new StdioClientTransport(new StdioClientTransportOptions
            {
                Name = "BraveSearch",
                Command = "npx",
                Arguments = ["-y", "@modelcontextprotocol/server-brave-search"],
                EnvironmentVariables = new Dictionary<string, string?>
                {
                    ["BRAVE_API_KEY"] = braveApiKey
                }
            });

            // Create MCP client using official SDK
            _client = await McpClient.CreateAsync(transport);
            _isConnected = true;

            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[BraveSearchMCP] Connection failed: {ex.Message}");
            if (ex.InnerException != null)
            {
                Console.WriteLine($"[BraveSearchMCP] Inner exception: {ex.InnerException.Message}");
            }
            return false;
        }
    }

    /// <summary>
    /// Executes a web search using the brave_web_search tool with retry logic
    /// </summary>
    public async Task<string> SearchAsync(string query)
    {
        if (!_isConnected || _client == null)
        {
            return "Error: MCP client not connected. Call ConnectAsync() first.";
        }

        // Allow 2 concurrent searches for parallelism
        await _searchLock.WaitAsync();
        try
        {
            Console.WriteLine($"[BraveSearch] Searching: '{query}'");

            // Prepare tool call arguments
            var arguments = new Dictionary<string, object?>
            {
                ["query"] = query,
                ["count"] = 5
            };

            // Call the MCP tool with retry logic for rate limits
            CallToolResult? result = null;
            int maxRetries = 3;
            Exception? lastException = null;

            for (int attempt = 1; attempt <= maxRetries; attempt++)
            {
                try
                {
                    result = await _client.CallToolAsync(
                        "brave_web_search",
                        arguments,
                        cancellationToken: CancellationToken.None
                    );
                    break; // Success - exit retry loop
                }
                catch (Exception ex)
                {
                    lastException = ex;
                    var errorMessage = ex.Message.ToLower();
                    var isRateLimitError = errorMessage.Contains("rate limit") ||
                                          errorMessage.Contains("429") ||
                                          errorMessage.Contains("too many requests");

                    Console.WriteLine($"[BraveSearchMCP] Search attempt {attempt}/{maxRetries} failed: {ex.Message}");

                    if (attempt < maxRetries)
                    {
                        // Exponential backoff: 500ms, 1000ms, 2000ms
                        var delay = TimeSpan.FromMilliseconds(500 * Math.Pow(2, attempt - 1));

                        // If rate limit error, use linear backoff instead
                        if (isRateLimitError)
                        {
                            delay = TimeSpan.FromMilliseconds(1000 * attempt); // 1s, 2s, 3s
                            Console.WriteLine($"[BraveSearchMCP] Rate limit detected - using extended backoff: {delay.TotalMilliseconds}ms");
                        }
                        else
                        {
                            Console.WriteLine($"[BraveSearchMCP] Retrying in {delay.TotalMilliseconds}ms...");
                        }

                        await Task.Delay(delay);
                    }
                }
            }

            if (result == null)
            {
                var errorMsg = lastException != null
                    ? $"Search failed after {maxRetries} attempts: {lastException.Message}"
                    : "No results returned from MCP server";
                Console.WriteLine($"[BraveSearchMCP] {errorMsg}");
                return errorMsg;
            }

            // Format and return results
            var formattedResults = FormatSearchResults(result, query);

            // Check if result is a rate limit error returned as text
            var isRateLimitResponse = formattedResults.Contains("Error: Rate limit exceeded") ||
                                     formattedResults.Contains("429") ||
                                     (formattedResults.Length < 100 && formattedResults.Contains("Error"));

            if (isRateLimitResponse)
            {
                Console.WriteLine($"[BraveSearchMCP] Rate limit error in response (length: {formattedResults.Length}): {formattedResults}");
                return formattedResults;
            }

            Console.WriteLine($"[BraveSearch] ✓ Complete ({formattedResults.Length} chars)");
            return formattedResults;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[BraveSearchMCP] Unexpected search error: {ex.Message}");
            return $"Search error: {ex.Message}";
        }
        finally
        {
            _searchLock.Release();
        }
    }

    /// <summary>
    /// Formats search results from MCP response
    /// </summary>
    private string FormatSearchResults(CallToolResult result, string query)
    {
        try
        {
            var output = new System.Text.StringBuilder();

            // Extract content from MCP response
            if (result.Content != null && result.Content.Count > 0)
            {
                foreach (var content in result.Content)
                {
                    // Check content type using Type property from ContentBlock
                    if (content.Type == "text" && content is TextContentBlock textBlock)
                    {
                        // Decode HTML entities and clean up
                        var cleanText = System.Net.WebUtility.HtmlDecode(textBlock.Text);

                        // Remove HTML tags if any
                        cleanText = System.Text.RegularExpressions.Regex.Replace(cleanText, "<[^>]+>", "");

                        output.AppendLine(cleanText);
                    }
                }

                // If we got results, return them
                if (output.Length > 0)
                {
                    return output.ToString().Trim();
                }
            }

            // If no content, show error with debug info
            var json = JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
            return $"ERROR: No search results\n\nRaw result:\n{json}";
        }
        catch (Exception ex)
        {
            return $"ERROR: {ex.Message}\n\nRaw result type: {result?.GetType().Name}";
        }
    }

    /// <summary>
    /// Properly disposes the MCP client
    /// </summary>
    public void Dispose()
    {
        try
        {
            // McpClient implements IAsyncDisposable
            if (_client != null)
            {
                _client.DisposeAsync().AsTask().Wait();
            }
            _isConnected = false;
            Console.WriteLine("[BraveSearchMCP] Disconnected");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[BraveSearchMCP] Cleanup error: {ex.Message}");
        }
    }

    /// <summary>
    /// Async disposal for proper cleanup
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_client != null)
            {
                await _client.DisposeAsync();
            }
            _isConnected = false;
            Console.WriteLine("[BraveSearchMCP] Disconnected");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[BraveSearchMCP] Cleanup error: {ex.Message}");
        }
    }
}
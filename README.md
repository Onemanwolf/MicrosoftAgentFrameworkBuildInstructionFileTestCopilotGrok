# Concurrent Multi-Agent Research System

A concurrent multi-agent research system built using Microsoft Agent Framework and Microsoft .NET SDK for MCP Servers and Clients.

## Features

- **Concurrent Agent Execution**: Two AI agents research topics simultaneously using fan-out/fan-in workflow patterns
- **Real Web Search**: Integrates with Brave Search via Model Context Protocol (MCP)
- **Session Memory**: Maintains conversation context across multiple queries
- **Microsoft Agent Framework**: Uses official Microsoft patterns for workflow orchestration
- **Rate Limit Handling**: Automatic retry logic with exponential backoff for API limits

## Prerequisites

- .NET 9.0 SDK
- Node.js and npx (for MCP server)
- OpenAI API Key
- Brave Search API Key (optional)

## Setup

1. Initialize user secrets:
   ```bash
   dotnet user-secrets init
   dotnet user-secrets set "OPENAI_API_KEY" "your-openai-key"
   dotnet user-secrets set "BRAVE_API_KEY" "your-brave-key"  # Optional
   ```

2. Restore packages:
   ```bash
   dotnet restore
   ```

3. Build:
   ```bash
   dotnet build
   ```

4. Run:
   ```bash
   dotnet run
   ```

## Usage

The application starts an interactive chatbot. Type your research questions and the system will:

1. Distribute queries to 2 concurrent research agents
2. Each agent performs web search using Brave Search MCP
3. Results are aggregated and presented with sources

### Commands

- Type any question to research
- `clear` or `reset` - Clear conversation history
- `history` - Show conversation history count
- `exit`, `quit`, or `bye` - Exit the application

## Architecture

- **ConcurrentStartExecutor**: Fans out queries to agents
- **ChatClientAgents**: Perform research with different strategies
- **ConcurrentAggregationExecutor**: Fans in and aggregates results
- **WorkflowBuilder**: Orchestrates the execution flow
- **MCP Integration**: Real-time web search via Brave Search

## Technologies

- Microsoft Agent Framework SDK
- Microsoft .NET SDK for MCP
- OpenAI GPT models
- Brave Search API
- Model Context Protocol
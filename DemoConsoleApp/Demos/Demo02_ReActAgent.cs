using Nexus.Core.Agent;
using Nexus.Core.Agent.Context;
using Nexus.Core.Agent.Messages;
using Nexus.Core.LLM;
using Nexus.Core.ReAct;
using Nexus.Core.Tools;

namespace DemoConsoleApp.Demos;

/// <summary>
/// DEMO 2: High-level ReActAgent.StreamAsync (string output)
/// Handles ALL IEvent types comprehensively.
/// </summary>
public static class Demo02_ReActAgent
{
    public static async Task RunAsync(ILlmProvider provider, string model, ILlmLogger logger)
    {
        Console.WriteLine("+---------------------------------------------+");
        Console.WriteLine("| DEMO 2: ReActAgent streaming (agent level) |");
        Console.WriteLine("+---------------------------------------------+");
        Console.WriteLine();

        var conversationStore = new InMemoryConversation();

        var modelConfig = new ModelConfig
        {
            Model = model,
            MaxTokens = 2048,
            Temperature = 0.7f,
        };

        var config = new ReActConfig
        {
            LlmProvider = provider,
            Tools = new ToolCollection(),
            ConversationStore = conversationStore,
            ModelConfig = modelConfig,
            MaxIterations = 3,
            SystemPrompt = "You are a helpful AI assistant. Be concise and accurate.",
            Logger = logger
        };

        var agent = new ReActAgent<string>("demo-agent", "DemoAgent", config);

        var runInput = new AgentRunInput
        {
            RunId = Guid.NewGuid().ToString("N"),
            InputMessages = new[]
            {
                new UserTextMessage
                {
                    Content = "What is the speed of light and why is it the cosmic speed limit?"
                }
            }.AsReadOnly()
        };

        Console.Write("Agent streaming...");
        Console.WriteLine();

        await Utils.StreamAgentToConsole(agent, "demo-thread-1", runInput);
    }
}

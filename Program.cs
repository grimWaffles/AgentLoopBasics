//Main Execution Block
using AgentLoop;

Dictionary<string, string> modelDict = new Dictionary<string, string>()
{
    {"1", "gemma3"},
    {"2", "qwen3.5"},
    {"3", "llama3.1"},
    {"4", "gemma4"}
};

string GetModelChoice()
{
    Console.WriteLine("Please select a model from the following:");
    foreach (KeyValuePair<string, string> kv in modelDict)
    {
        Console.WriteLine($"{kv.Key}. {kv.Value.ToUpper()}");
    }

    while (true)
    {
        Console.Write("Model = ");
        string? modelChoice = Console.ReadLine()?.Trim();

        if (modelChoice != null && modelDict.TryGetValue(modelChoice, out string? model))
        {
            return model;
        }

        Console.WriteLine("Please select a model from the list");
    }
}

OllamaAgent agent = new OllamaAgent();

Console.WriteLine("Welcome to Agentic Loop 101!");

string selectedModel = GetModelChoice();

//Chat API
Console.WriteLine($"Running the agent using {selectedModel.ToUpper()}");
await new OllamaAgent().StartAgentLoop(selectedModel);
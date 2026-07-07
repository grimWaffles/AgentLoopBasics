using AgentLoop;
using System.Net.Http.Json;
using System.Text.Json;
using static System.Net.WebRequestMethods;

#region Variables and Consts
const string OLLAMA_GENERATE_URL = "http://localhost:11434/api/generate";
const string OLLAMA_CHAT_URL = "http://localhost:11434/api/chat";

Dictionary<string, string> modelDict = new Dictionary<string, string>()
{
    {"1", "gemma3"},
    {"2", "qwen3.5"},
    {"3", "llama3.1"}
};

#endregion

#region Helper Functions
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
        var modelChoice = Console.ReadLine()?.Trim().ToString();
        modelDict.TryGetValue(modelChoice, out string model);

        if (model == null)
        {
            Console.WriteLine("Please select a model from the list");
        }
        else
        {
            return model;
        }
    }
}

string GetUserPrompt()
{
    Console.Write("Message: ");
    var input = Console.ReadLine().Trim();

    if (input == "def")
    {
        return "what is 1+5+2/5-9*85+6/8+1?";
    }

    return input == null ? "" : input;
}
#endregion

async Task GenerateBasicQaResponse(string selectedModel)
{
    string prompt = GetUserPrompt();

    RequestPayloadForGenApi payload = new RequestPayloadForGenApi(selectedModel, prompt, false);

    using HttpClient http = new HttpClient()
    {
        Timeout = TimeSpan.FromMinutes(5)
    };

    HttpResponseMessage? response = await http.PostAsJsonAsync(OLLAMA_GENERATE_URL, payload);

    response.EnsureSuccessStatusCode();

    var result = await response.Content.ReadFromJsonAsync<OllamaResponseForGenApi>();

    Console.WriteLine($"Answer: {result?.Response}");
}

static string GetStringArg(Dictionary<string, object> args, string key)
{
    if (!args.TryGetValue(key, out var val) || val is null) return "";

    if (val is JsonElement je)
        return je.ValueKind == JsonValueKind.String ? je.GetString() ?? "" : je.ToString();

    return val.ToString() ?? "";
}

static bool GetBoolArg(Dictionary<string, object> args, string key, bool defaultValue)
{
    if (!args.TryGetValue(key, out var val) || val is null) return defaultValue;

    if (val is JsonElement je)
    {
        return je.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String => bool.TryParse(je.GetString(), out var b) && b,
            _ => defaultValue
        };
    }

    return defaultValue;
}

async Task<string> ExecuteToolAsync(ToolCall call)
{
    switch (call.Function.Name)
    {
        case "read_file":
            {
                string filename = GetStringArg(call.Function.Arguments, "filename");
                return await ToolExecutor.ReadFileTool_Execute(filename);
            }

        case "write_file":
            {
                string filename = GetStringArg(call.Function.Arguments, "filename");
                string content = GetStringArg(call.Function.Arguments, "content");
                bool append = GetBoolArg(call.Function.Arguments, "append", defaultValue: false);
                return await ToolExecutor.WriteFileTool_Execute(filename, content, append);
            }

        default:
            return $"Error: unknown tool '{call.Function.Name}'";
    }
}

async Task<ChatResponseMessage?> SendChatRequest(HttpClient http, ChatRequestPayload payload)
{
    try
    {
        HttpResponseMessage response = await http.PostAsJsonAsync(
        OLLAMA_CHAT_URL, payload);

        ChatResponsePayload? result = await response.Content.ReadFromJsonAsync<ChatResponsePayload>();
        return result?.Message;
    }
    catch (Exception e)
    {
        Console.WriteLine($"Agent: Error communicating with the server");
        Console.WriteLine($"Agent: Error:{e.Message}");
        Console.WriteLine($"Agent: ST:{e.StackTrace}");
        return null;
    }
}

async Task StartAgentLoop(string model)
{
    string prerequisites = @"
        You are a helpful AI assistant.Maintain context from previous messages.
        You have access to a read_file tool and a write file_tool. 
        Only use it when the user explicitly asks about the contents of a file.
        For all other questions, respond normally in plain text without calling any tool.
    ";

    List<Message> messageHistory = new List<Message>()
    {
        new Message("system",prerequisites)
    };

    using HttpClient http = new HttpClient()
    {
        Timeout = TimeSpan.FromMinutes(15)
    };

    while (true)
    {
        string prompt = GetUserPrompt();

        if (prompt == "exit")
        {
            break;
        }

        messageHistory.Add(new Message("user", prompt));

        try
        {
            //Prepare the payload
            List<Tool> tools = new List<Tool>() { ToolRegistry.ReadFileTool, ToolRegistry.WriteFileTool};

            ChatRequestPayload payload = new ChatRequestPayload(model, messageHistory, false, tools);

            try
            {
                ChatResponseMessage responseMessage = await SendChatRequest(http, payload);

                if (responseMessage == null)
                {
                    Console.WriteLine($"Agent: Could not find a response");
                    continue;
                }

                if (responseMessage.ToolCalls != null && responseMessage.ToolCalls.Count > 0)
                {
                    messageHistory.Add(new Message("assistant", responseMessage.Content ?? ""));

                    foreach (ToolCall call in responseMessage.ToolCalls)
                    {
                        string result = await ExecuteToolAsync(call);
                        messageHistory.Add(new Message("tool", result));

                        payload.Messages = messageHistory;

                        responseMessage = await SendChatRequest(http, payload);
                    }

                    payload.Messages = messageHistory;

                    responseMessage = await SendChatRequest(http, payload);

                    if (responseMessage is null)
                    {
                        Console.WriteLine("Agent: (no response received)");
                        break;
                    }
                }

                messageHistory.Add(new Message(responseMessage.Role, responseMessage.Content));

                Console.WriteLine($"Agent: {responseMessage.Content}");
            }
            catch (Exception e)
            {
                Console.WriteLine("Agent: Failed to parse my response");
                Console.WriteLine($"Error: {e.Message}");
                Console.WriteLine($"StackTrace: {e.StackTrace}");
            }
        }
        catch (Exception e)
        {
            Console.WriteLine($"Failed to communicate with model. Error: {e.Message}");
        }
    }
    http.Dispose();
}

//Main Execution Block
Console.WriteLine("Welcome to Agentic Loop 101!");

string selectedModel = GetModelChoice();

//Basic Generation API
//await GenerateBasicQaResponse(selectedModel);

//Chat API
Console.WriteLine($"Running the agent using {selectedModel.ToUpper()}");
await StartAgentLoop(selectedModel);

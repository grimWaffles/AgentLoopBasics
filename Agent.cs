using System;
using System.Collections.Generic;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace AgentLoop
{
    public class OllamaAgent
    {
        const string OLLAMA_GENERATE_URL = "http://localhost:11434/api/generate";
        const string OLLAMA_CHAT_URL = "http://localhost:11434/api/chat";

        // Once the conversation (excluding the system message) exceeds this many messages,
        // the oldest ones get summarized and collapsed into a single note.
        const int MAX_HISTORY_MESSAGES = 20;

        // How many of the most recent messages to always keep verbatim (never summarized).
        const int KEEP_RECENT_MESSAGES = 10;

        public async Task StartAgentLoop(string model)
        {
            string prerequisites = @"
                You are a helpful AI assistant. Maintain context from previous messages.
                You have access to a read_file tool and a write_file tool.
                Only use it when the user explicitly asks about the contents of a file.
                For all other questions, respond normally in plain text without calling any tool.
            ";

            List<Message> messageHistory = new List<Message>()
            {
                new Message("system", prerequisites)
            };

            using HttpClient http = new HttpClient()
            {
                Timeout = TimeSpan.FromMinutes(15)
            };

            List<Tool> tools = GetTools();

            while (true)
            {
                string prompt = GetUserPrompt();

                if (prompt == "exit")
                {
                    break;
                }

                messageHistory.Add(new Message("user", prompt));

                await TrimHistoryIfNeeded(http, model, messageHistory);

                try
                {
                    ChatRequestPayload payload = new ChatRequestPayload(model, messageHistory, false, tools);

                    try
                    {
                        ChatResponseMessage? responseMessage = await SendChatRequestStreaming(http, payload, isFinalResponse: false);

                        if (responseMessage == null)
                        {
                            Console.WriteLine($"Agent: Could not find a response");
                            continue;
                        }

                        if (responseMessage.ToolCalls != null && responseMessage.ToolCalls.Count > 0)
                        {
                            messageHistory.Add(new Message("assistant", responseMessage.Content ?? ""));

                            // Execute every tool call the model requested (reads run concurrently,
                            // writes run one at a time) and feed the results back into the conversation
                            // before asking the model for its final answer.
                            List<string> toolResults = await ExecuteToolCallsAsync(responseMessage.ToolCalls);
                            for (int i = 0; i < responseMessage.ToolCalls.Count; i++)
                            {
                                messageHistory.Add(new Message("tool", toolResults[i]));
                            }

                            // Ask the model once, after all tool results are in, for its follow-up response.
                            payload.Messages = messageHistory;
                            responseMessage = await SendChatRequestStreaming(http, payload, isFinalResponse: true);

                            if (responseMessage is null)
                            {
                                Console.WriteLine("Agent: (no response received)");
                                break;
                            }
                        }

                        messageHistory.Add(new Message(responseMessage.Role, responseMessage.Content));
                    }
                    catch (IOException e)
                    {
                        Console.WriteLine("Agent: A file operation failed while running a tool.");
                        Console.WriteLine($"Error: {e.Message}");
                    }
                    catch (UnauthorizedAccessException e)
                    {
                        Console.WriteLine("Agent: Permission denied while running a tool.");
                        Console.WriteLine($"Error: {e.Message}");
                    }
                    catch (NullReferenceException e)
                    {
                        Console.WriteLine("Agent: Got an incomplete response and couldn't process it.");
                        Console.WriteLine($"Error: {e.Message}");
                    }
                    catch (Exception e)
                    {
                        Console.WriteLine("Agent: Failed to process my response");
                        Console.WriteLine($"Error: {e.Message}");
                        Console.WriteLine($"StackTrace: {e.StackTrace}");
                    }
                }
                catch (Exception e)
                {
                    Console.WriteLine($"Agent: Unexpected failure this turn. Error: {e.Message}");
                }
            }
        }

        private async Task<ChatResponseMessage?> SendChatRequest(HttpClient http, ChatRequestPayload payload)
        {
            try
            {
                HttpResponseMessage response = await http.PostAsJsonAsync(OLLAMA_CHAT_URL, payload);

                ChatResponsePayload? result = await response.Content.ReadFromJsonAsync<ChatResponsePayload>();
                return result?.Message;
            }
            catch (HttpRequestException e)
            {
                Console.WriteLine("Agent: Could not reach the Ollama server. Is it running?");
                Console.WriteLine($"Agent: Error: {e.Message}");
                return null;
            }
            catch (TaskCanceledException)
            {
                Console.WriteLine("Agent: The request timed out waiting for a response.");
                return null;
            }
            catch (JsonException e)
            {
                Console.WriteLine("Agent: The server's response wasn't valid JSON and could not be parsed.");
                Console.WriteLine($"Agent: Error: {e.Message}");
                return null;
            }
            catch (Exception e)
            {
                Console.WriteLine("Agent: Unexpected error communicating with the server");
                Console.WriteLine($"Agent: Error:{e.Message}");
                Console.WriteLine($"Agent: ST:{e.StackTrace}");
                return null;
            }
        }

        private async Task<ChatResponseMessage?> SendChatRequestStreaming(HttpClient http, ChatRequestPayload payload, bool isFinalResponse)
        {
            payload.Stream = true;

            try
            {
                using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, OLLAMA_CHAT_URL)
                {
                    Content = JsonContent.Create(payload)
                };

                using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
                response.EnsureSuccessStatusCode();

                using Stream stream = await response.Content.ReadAsStreamAsync();
                using StreamReader reader = new StreamReader(stream);

                ChatResponseMessage? finalMessage = null;
                string accumulatedContent = "";

                // If this response could still turn into a tool call, hold off printing "Agent: "
                // until we know for sure — otherwise we'd print pre-tool-call reasoning as if it
                // were a real answer to the user.
                if (isFinalResponse)
                {
                    Console.Write("Agent: ");
                }

                while (!reader.EndOfStream)
                {
                    string? line = await reader.ReadLineAsync();
                    if (string.IsNullOrWhiteSpace(line)) continue;

                    ChatResponsePayload? chunk = JsonSerializer.Deserialize<ChatResponsePayload>(line);
                    if (chunk?.Message == null) continue;

                    if (!string.IsNullOrEmpty(chunk.Message.Content))
                    {
                        if (isFinalResponse)
                        {
                            Console.Write(chunk.Message.Content);
                        }

                        accumulatedContent += chunk.Message.Content;
                    }

                    if (chunk.Message.ToolCalls != null && chunk.Message.ToolCalls.Count > 0)
                    {
                        finalMessage = chunk.Message;
                    }

                    if (chunk.Done)
                    {
                        finalMessage ??= chunk.Message;
                        finalMessage.Content = accumulatedContent;
                    }
                }

                if (isFinalResponse)
                {
                    Console.WriteLine();
                }
                else if (finalMessage != null && (finalMessage.ToolCalls == null || finalMessage.ToolCalls.Count == 0))
                {
                    // Turned out not to call a tool after all — this was the real answer, so print it now.
                    Console.WriteLine($"Agent: {accumulatedContent}");
                }

                return finalMessage;
            }
            catch (HttpRequestException e)
            {
                Console.WriteLine("Agent: Could not reach the Ollama server. Is it running?");
                Console.WriteLine($"Agent: Error: {e.Message}");
                return null;
            }
            catch (TaskCanceledException)
            {
                Console.WriteLine("Agent: The request timed out waiting for a response.");
                return null;
            }
            catch (JsonException e)
            {
                Console.WriteLine("Agent: A streamed chunk wasn't valid JSON and could not be parsed.");
                Console.WriteLine($"Agent: Error: {e.Message}");
                return null;
            }
            catch (Exception e)
            {
                Console.WriteLine("Agent: Unexpected error communicating with the server");
                Console.WriteLine($"Agent: Error:{e.Message}");
                Console.WriteLine($"Agent: ST:{e.StackTrace}");
                return null;
            }
        }

        private async Task<string> SummarizeMessages(HttpClient http, string model, List<Message> messagesToSummarize)
        {
            string transcript = string.Join(
                "\n",
                messagesToSummarize.Select(m => $"{m.Role}: {m.Content}")
            );

            List<Message> summaryRequest = new List<Message>()
    {
        new Message("system", "Summarize the following conversation history concisely, preserving any facts, decisions, or details that would matter for continuing the conversation. Respond with only the summary, no preamble."),
        new Message("user", transcript)
    };

            ChatRequestPayload summaryPayload = new ChatRequestPayload(model, summaryRequest, false, new List<Tool>());

            ChatResponseMessage? summaryResponse = await SendChatRequest(http, summaryPayload);

            return summaryResponse?.Content ?? "(earlier conversation could not be summarized)";
        }

        private async Task TrimHistoryIfNeeded(HttpClient http, string model, List<Message> messageHistory)
        {
            // messageHistory[0] is always the system prompt; everything after it is the actual conversation.
            List<Message> conversation = messageHistory.Skip(1).ToList();

            if (conversation.Count <= MAX_HISTORY_MESSAGES)
            {
                return;
            }

            int summarizeCount = conversation.Count - KEEP_RECENT_MESSAGES;
            List<Message> toSummarize = conversation.Take(summarizeCount).ToList();
            List<Message> toKeep = conversation.Skip(summarizeCount).ToList();

            string summaryText = await SummarizeMessages(http, model, toSummarize);

            messageHistory.RemoveRange(1, messageHistory.Count - 1);
            messageHistory.Add(new Message("system", $"Summary of earlier conversation:\n{summaryText}"));
            messageHistory.AddRange(toKeep);

            Console.WriteLine($"[Trimmed {summarizeCount} older messages into a summary to stay within context limits]");
        }

        private async Task<List<string>> ExecuteToolCallsAsync(List<ToolCall> calls)
        {
            string?[] results = new string?[calls.Count];

            List<int> writeIndices = new List<int>();
            List<(int Index, Task<string> Task)> readTasks = new List<(int, Task<string>)>();

            // Split calls into reads (safe to run concurrently) and writes (kept sequential
            // to avoid interleaving/races if the model targets the same file twice in one turn).
            for (int i = 0; i < calls.Count; i++)
            {
                if (calls[i].Function.Name == "write_file")
                {
                    writeIndices.Add(i);
                }
                else
                {
                    readTasks.Add((i, ExecuteToolAsync(calls[i])));
                }
            }

            if (readTasks.Count > 0)
            {
                await Task.WhenAll(readTasks.Select(t => t.Task));

                foreach ((int index, Task<string> task) in readTasks)
                {
                    results[index] = task.Result;
                }
            }

            foreach (int index in writeIndices)
            {
                results[index] = await ExecuteToolAsync(calls[index]);
            }

            return results.Select(r => r ?? "").ToList();
        }

        private async Task<string> ExecuteToolAsync(ToolCall call)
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

        private string GetStringArg(Dictionary<string, object> args, string key)
        {
            if (!args.TryGetValue(key, out var val) || val is null) return "";

            if (val is JsonElement je)
                return je.ValueKind == JsonValueKind.String ? je.GetString() ?? "" : je.ToString();

            return val.ToString() ?? "";
        }

        private bool GetBoolArg(Dictionary<string, object> args, string key, bool defaultValue)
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

        #region Helper Functions
        

        private List<Tool> GetTools()
        {
            return new List<Tool>() { ToolRegistry.ReadFileTool, ToolRegistry.WriteFileTool };
        }

        private string GetUserPrompt()
        {
            Console.Write("Message: ");
            string? input = Console.ReadLine()?.Trim();

            if (input == "def")
            {
                return "what is 1+5+2/5-9*85+6/8+1?";
            }

            return input ?? "";
        }
        #endregion
    }
}

using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json.Serialization;

namespace AgentLoop
{
    public class RequestPayloadForGenApi
    {
        public RequestPayloadForGenApi(string model, string Message, bool stream)
        {
            this.Model = model; this.Prompt = Message; this.Stream = stream;
        }

        public string Model { get; set; }
        public string Prompt { get; set; }
        public bool Stream { get; set; }
    }

    public class OllamaResponseForGenApi
    {
        public string Model { get; set; }
        public string CreatedAt { get; set; }
        public string Response { get; set; }
        public bool Done { get; set; }
        public string DoneReason { get; set; }
    }

    public class Message
    {
        public Message(string role, string content)
        {
            this.Role = role; this.Content = content;
        }
        public string Role { get; set; }
        public string Content { get; set; }
    }

    public class ChatRequestPayload
    {
        public ChatRequestPayload(string model, List<Message> messages, bool stream, List<Tool>? tools)
        {
            this.Model = model;
            this.Messages = messages;
            this.Stream = stream;
            this.Tools = tools;
        }

        [JsonPropertyName("model")]
        public string Model { get; set; }

        [JsonPropertyName("messages")]
        public List<Message> Messages { get; set; }

        [JsonPropertyName("stream")]
        public bool Stream { get; set; } = false;

        [JsonPropertyName("done")]
        public bool Done { get; set; } = false;

        [JsonPropertyName("tools")]
        public List<Tool>? Tools { get; set; }
    }

    public class ChatResponsePayload
    {
        [JsonPropertyName("model")]
        public string Model { get; set; }

        [JsonPropertyName("created_at")]
        public DateTime CreatedAt { get; set; }

        [JsonPropertyName("message")]
        public ChatResponseMessage Message { get; set; }

        [JsonPropertyName("done")]
        public bool Done { get; set; }

        [JsonPropertyName("done_reason")]
        public string DoneReason { get; set; }

        [JsonPropertyName("total_duration")]
        public long TotalDuration { get; set; }

        [JsonPropertyName("load_duration")]
        public long LoadDuration { get; set; }

        [JsonPropertyName("prompt_eval_count")]
        public long PromptEvalCount { get; set; }

        [JsonPropertyName("prompt_eval_duration")]
        public long PromptEvalDuration { get; set; }

        [JsonPropertyName("eval_count")]
        public long EvalCount { get; set; }

        [JsonPropertyName("eval_duration")]
        public long EvalDuration { get; set; }

        [JsonPropertyName("logprobs")]
        public List<LogProbEntry> Logprobs { get; set; }
    }

    public class ChatResponseMessage
    {
        [JsonPropertyName("role")]
        public string Role { get; set; }

        [JsonPropertyName("content")]
        public string Content { get; set; }

        [JsonPropertyName("thinking")]
        public string Thinking { get; set; }

        [JsonPropertyName("tool_calls")]
        public List<ToolCall> ToolCalls { get; set; }

        [JsonPropertyName("images")]
        public List<string> Images { get; set; }
    }

    public class ToolCall
    {
        [JsonPropertyName("function")]
        public ToolCallFunction Function { get; set; }
    }

    public class ToolCallFunction
    {
        [JsonPropertyName("name")]
        public string Name { get; set; }

        [JsonPropertyName("description")]
        public string Description { get; set; }

        [JsonPropertyName("arguments")]
        public Dictionary<string, object> Arguments { get; set; }
    }

    public class LogProbEntry
    {
        [JsonPropertyName("token")]
        public string Token { get; set; }

        [JsonPropertyName("logprob")]
        public double Logprob { get; set; }

        [JsonPropertyName("bytes")]
        public List<int> Bytes { get; set; }

        [JsonPropertyName("top_logprobs")]
        public List<TopLogProb> TopLogprobs { get; set; }
    }

    public class TopLogProb
    {
        [JsonPropertyName("token")]
        public string Token { get; set; }

        [JsonPropertyName("logprob")]
        public double Logprob { get; set; }

        [JsonPropertyName("bytes")]
        public List<int> Bytes { get; set; }
    }

    #region Tool Models
    public class ToolProperty
    {
        [JsonPropertyName("type")]
        public string Type { get; set; }

        [JsonPropertyName("description")]
        public string Description { get; set; }
    }

    public class ToolParameter
    {
        [JsonPropertyName("type")]
        public string Type { get; set; } = "object";

        [JsonPropertyName("properties")]
        public Dictionary<string, ToolProperty> Properties { get; set; }

        [JsonPropertyName("required")]
        public List<string> Required { get; set; }
    }

    public class ToolDefinition
    {
        [JsonPropertyName("name")]
        public string Name { get; set; }

        [JsonPropertyName("description")]
        public string Description { get; set; }

        [JsonPropertyName("parameters")]
        public ToolParameter Parameters { get; set; }
    }

    public class Tool
    {
        [JsonPropertyName("type")]
        public string Type { get; set; } = "function";

        [JsonPropertyName("function")]
        public ToolDefinition Function { get; set; }
    }
    #endregion
}

# Ollama Agent — Architecture & Ground Rules

This document is the reference schematic for this codebase. Anything that touches the agent loop, tool execution, or history management should conform to what's described here, so we don't have to re-derive the design each time.

---

## 1. Components & Responsibilities

| Component | File/Class | Responsibility |
|---|---|---|
| Agent loop | `OllamaAgent.StartAgentLoop` | Owns the conversation, drives request/response cycle, decides when to summarize history |
| HTTP layer | `SendChatRequest`, `SendChatRequestStreaming` | Talks to Ollama's `/api/chat`; one buffered, one streaming |
| History trimmer | `TrimHistoryIfNeeded`, `SummarizeMessages` | Keeps context bounded by collapsing old turns into a summary |
| Tool dispatcher | `ExecuteToolCallsAsync`, `ExecuteToolAsync` | Maps a model's tool call to the actual implementation, controls concurrency |
| Tool implementations | `ToolExecutor` | The actual file I/O logic behind each tool |
| Tool schema | `ToolRegistry` | The JSON-schema-shaped definitions the model sees (name, description, params) |

**Rule:** these five responsibilities stay separated. Don't let `ToolExecutor` know about `Message`/history, don't let the agent loop do raw file I/O, don't put prompt/schema text inside `ToolExecutor`.

---

## 2. Message History Schematic

```
messageHistory[0]                = system prompt (or later, the rolling summary)
messageHistory[1 .. N]           = alternating user / assistant / tool messages
```

Rules:
- `messageHistory[0]` is **always** treated as the system slot. `TrimHistoryIfNeeded` assumes this and does `Skip(1)` — never insert another system message elsewhere in the list.
- **Trigger:** once `conversation.Count > MAX_HISTORY_MESSAGES` (currently 20, excluding the system message).
- **Kept verbatim:** the most recent `KEEP_RECENT_MESSAGES` (currently 10).
- **Collapsed:** everything older than that gets sent to `SummarizeMessages`, and the result replaces `messageHistory[0]` as `"Summary of earlier conversation:\n{summary}"`. The original system prompt text is **discarded** at that point — if the system prompt has rules the model must keep obeying after a summarization, they need to be folded into the summary prompt or re-appended, otherwise they're silently lost after the first trim.
- Trimming runs once per turn, **before** the chat request is sent (`await TrimHistoryIfNeeded(...)` happens before `ChatRequestPayload` is built).

If you change `MAX_HISTORY_MESSAGES` / `KEEP_RECENT_MESSAGES`, keep `MAX_HISTORY_MESSAGES > KEEP_RECENT_MESSAGES`, otherwise `summarizeCount` goes negative/zero and nothing gets summarized.

---

## 3. Turn Lifecycle (per user message)

```
1. Read prompt (GetUserPrompt) -> "exit" breaks the loop
2. Append user message to history
3. TrimHistoryIfNeeded (may collapse older turns into a summary)
4. Build ChatRequestPayload(model, history, stream=false-by-default, tools)
5. SendChatRequestStreaming(isFinalResponse: false)
     -> model may respond with plain text, or with tool_calls
6. If tool_calls present:
     a. Append assistant message (content may be empty) to history
     b. ExecuteToolCallsAsync -> reads run concurrently, writes run sequentially
     c. Append one "tool" role message per tool result, in call order
     d. SendChatRequestStreaming(isFinalResponse: true)  <-- the user-visible answer
7. Append the final assistant message to history
```

**Rule — printing discipline:** `isFinalResponse` controls whether streamed tokens are printed live.
- `false` (first call): tokens are buffered, not printed, because they might turn out to be tool-call reasoning rather than a real answer. If it turns out *not* to be a tool call, the accumulated text is printed once at the end as `Agent: {text}`.
- `true` (post-tool-call or non-tool answer path): `"Agent: "` is printed immediately and tokens stream live.

Don't set `isFinalResponse: true` on a call that could still resolve to a tool call — that would print partial "thinking" text to the user before we know it's not a real answer.

---

## 4. Tool Call Contract

- Every tool call in a single model turn is executed, in the order Ollama returned them, and produces exactly one `"tool"` role message per call — order matters because results are appended `for i in ToolCalls.Count`.
- Concurrency rule: `write_file` calls are serialized; every other tool name is treated as a "read" and run in parallel via `Task.WhenAll`. **If a new tool is added that mutates state, add its name to the write-classification branch in `ExecuteToolCallsAsync`** (currently a hardcoded `== "write_file"` check) or it will incorrectly run concurrently with other writes.
- Unknown tool name → `ExecuteToolAsync` returns `"Error: unknown tool '{name}'"` as the tool result (not an exception) — errors are conversational, not thrown, at this layer.
- Argument extraction goes through `GetStringArg` / `GetBoolArg`, which unwrap `JsonElement` first. **Any new tool argument helper must follow this same JsonElement-aware pattern** — don't assume `args[key]` is already a native CLR type.

### Adding a new tool — checklist
1. Implement the logic in `ToolExecutor` as `public static async Task<string> XTool_Execute(...)`, returning a human-readable string (success or `"Error: ..."`), never throwing for expected failure modes.
2. Register its schema in `ToolRegistry` (`Name`, `Description`, `Parameters.Properties`, `Required`). The `Description` is the model's only signal for *when* to call it — keep the "ignore this tool unless..." negative guidance pattern already used, since the system prompt tells the model to default to plain text.
3. Add it to `GetTools()`'s returned list (or `ToolRegistry.AllTools` if that's the source of truth going forward — currently these two lists are maintained separately and must be kept in sync manually).
4. Add a `case "x_tool":` branch in `ExecuteToolAsync` that pulls args via `GetStringArg`/`GetBoolArg` and calls the executor.
5. If it mutates state, add its name to the write/serialize branch in `ExecuteToolCallsAsync`.

---

## 5. File Access Contract

- All file paths go through `FileToolUtils.ResolveSafePath(filename)` before touching disk. A `null` return means "reject" — both read and write paths must treat `null` as a hard error string, never fall back to the raw `filename`.
- Write path enforces a 1 MB UTF-8 byte-size cap on `content` before any I/O happens.
- `WriteFileTool_Execute` creates the destination directory (`Directory.CreateDirectory`) but relies entirely on `ResolveSafePath` to keep that directory inside the allowed root — this function does not itself re-validate the path.
- Any new file-touching tool must route through `ResolveSafePath` the same way; don't call `File.*` directly against a raw user-supplied filename anywhere.

---

## 6. Error Handling Convention

Two layers, deliberately different:

- **HTTP/parsing layer** (`SendChatRequest*`): catches `HttpRequestException`, `TaskCanceledException`, `JsonException`, then a generic `Exception` — each with a distinct, user-facing `"Agent: ..."` message, and returns `null` on failure. Callers must null-check.
- **Agent loop layer**: wraps the per-turn logic in nested try/catch blocks catching `IOException`, `UnauthorizedAccessException`, `NullReferenceException`, then generic `Exception`, each printed but **non-fatal** — the loop always continues to the next prompt.

**Rule:** never let an exception from a tool or HTTP call escape the loop and kill the process; every catch block ends with the loop implicitly continuing (`continue` or just falling through to the next iteration), not `break`, except when `SendChatRequestStreaming` legitimately returns `null` after a tool call (treated as "give up on this turn").

---

## 7. Constants Reference

| Constant | Value | Meaning |
|---|---|---|
| `OLLAMA_CHAT_URL` | `http://localhost:11434/api/chat` | Single endpoint used for chat, tool turns, and summarization |
| `MAX_HISTORY_MESSAGES` | 20 | Trim trigger threshold (excludes system message) |
| `KEEP_RECENT_MESSAGES` | 10 | Verbatim tail kept on every trim |

Changing these is a config change, not a structural one — no other rule in this doc depends on their exact values, only their relative ordering (`MAX > KEEP`).

---

## 8. Known Sharp Edges (intentional, not bugs — flag before "fixing")

- System prompt content is lost after the first summarization (see §2) — by design today, but worth confirming before assuming it's a bug.
- `ToolRegistry.AllTools` and `OllamaAgent.GetTools()` are two separate lists; keeping a tool registered in only one will desync the schema sent to the model from what `ExecuteToolAsync` can actually handle.
- Write-vs-read classification in `ExecuteToolCallsAsync` is a string match on `"write_file"`, not a property on `Tool`/`ToolCall` — extend the check itself when adding tools, don't assume it'll generalize automatically.

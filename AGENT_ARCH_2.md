````markdown
# AI Agent Tool Architecture Specification

Version: 1.0

---

# Purpose

This document defines the architecture, responsibilities, naming conventions, and implementation rules for the AI Agent tool system.

Its purpose is to ensure that every future tool follows the same design without needing to re-explain the architecture.

The architecture is intentionally simple:

```
LLM
   │
   ▼
ToolRegistry
   │
   ▼
Agent Tool Dispatcher
   │
   ▼
ToolExecutor
   │
   ▼
Utility Classes / Business Logic
```

The LLM never performs work directly.

It only requests a tool.

The Agent executes the requested tool.

The ToolExecutor performs the action.

Utility classes contain reusable helper logic.

---

# Architecture

## 1. Agent

Responsible for:

- Sending available tools to the LLM.
- Receiving tool calls.
- Validating tool existence.
- Calling the appropriate ToolExecutor method.
- Returning tool results back to the LLM.
- Continuing the conversation after tool execution.

The Agent **must never contain business logic**.

It only orchestrates.

---

## 2. ToolRegistry

Purpose:

Provide a centralized definition of every tool exposed to the LLM.

Each tool contains only metadata.

Example:

- Tool name
- Description
- Parameters
- Required parameters

No execution logic belongs here.

Example:

```text
read_file
write_file
search_files
calculate
http_get
```

All tools must be added to

```csharp
ToolRegistry.AllTools
```

so the Agent can expose them to the LLM.

---

## 3. ToolExecutor

Purpose:

Contains the implementation of every tool.

Every tool should have exactly one execution method.

Example:

```csharp
ReadFileTool_Execute(...)
```

```csharp
WriteFileTool_Execute(...)
```

Execution methods should:

- Validate inputs.
- Call helper classes.
- Handle exceptions.
- Return user-readable strings.

They should not know anything about the LLM.

---

## 4. Utility Classes

Utility classes contain reusable code.

Example:

```
FileToolUtils
```

Responsibilities include:

- Path validation
- File safety
- Helper methods
- Parsing
- Shared reusable logic

Utilities should not know about tools or the Agent.

---

# Design Principles

The architecture follows:

- Single Responsibility Principle
- Functional separation
- Stateless execution
- Tool isolation
- Explicit validation

Every layer has one responsibility.

---

# Tool Naming Convention

Tool names exposed to the LLM use snake_case.

Example:

```
read_file
write_file
delete_file
list_directory
```

Execution methods use PascalCase.

Example:

```csharp
ReadFileTool_Execute(...)
```

```csharp
DeleteFileTool_Execute(...)
```

---

# Tool Definition Rules

Every tool must define:

Name

Description

Parameters

Required parameters

Example:

```csharp
new Tool()
{
    Function = new ToolDefinition()
    {
        Name = "...",
        Description = "...",
        Parameters = ...
    }
}
```

Descriptions should explain:

- What the tool does
- When it should be used
- When it should NOT be used

Example:

Good:

> Reads a text file from the allowed working directory. Ignore this tool unless the user explicitly asks to read a file.

Bad:

> Reads files.

The better the description, the fewer hallucinated tool calls.

---

# Parameter Rules

Parameters should:

- be minimal
- be strongly typed
- contain descriptions

Example:

```text
filename
```

Good description:

```
The file name to read, e.g. notes.txt
```

Bad:

```
file
```

---

# Tool Execution Rules

Every execution method should follow this pattern.

## Step 1

Validate parameters.

Example:

- null checks
- range checks
- permissions
- file safety

---

## Step 2

Resolve resources.

Example:

```
ResolveSafePath()
```

---

## Step 3

Verify existence if required.

Example:

```
File.Exists(...)
```

---

## Step 4

Perform the action.

---

## Step 5

Catch exceptions.

Never allow exceptions to escape into the Agent.

---

## Step 6

Return a readable string.

Good:

```
Success: wrote 523 bytes.
```

Good:

```
Error: file not found.
```

Bad:

Returning stack traces.

---

# Return Value Rules

Current architecture returns:

```csharp
Task<string>
```

Every tool returns a human-readable message.

Possible formats:

```
Success: ...
```

```
Error: ...
```

```
Warning: ...
```

Future versions may introduce structured tool results, but all current tools should follow the string-based contract.

---

# Error Handling

Every tool must:

- Catch all exceptions.
- Return readable messages.
- Never crash the Agent.

Pattern:

```csharp
try
{
}
catch(Exception ex)
{
    return $"Error: {ex.Message}";
}
```

---

# Security Rules

Every tool must assume user input is untrusted.

Always validate.

Examples:

- Validate paths
- Validate URLs
- Validate IDs
- Validate file sizes
- Validate argument ranges

Never trust LLM-generated arguments.

---

# File Tool Rules

All file operations must remain inside the approved working directory.

Never allow:

- ..
- absolute paths
- drive letters
- symbolic traversal

All paths must be resolved through:

```
FileToolUtils.ResolveSafePath(...)
```

No tool may bypass this.

---

# Tool Independence

Tools should never call one another.

Good:

```
Agent
    ↓
ToolExecutor
    ↓
Utility
```

Bad:

```
ReadFileTool

↓

WriteFileTool

↓

DeleteFileTool
```

Tools should remain independent.

---

# Stateless Design

ToolExecutor should not contain:

- cached state
- conversation history
- user memory

Every execution should be independent.

---

# Adding a New Tool

## Step 1

Create execution method.

Example:

```csharp
public static Task<string> SearchFilesTool_Execute(...)
```

---

## Step 2

Create Tool definition.

```csharp
SearchFilesTool
```

---

## Step 3

Add it to

```csharp
ToolRegistry.AllTools
```

---

## Step 4

Update the Agent dispatcher.

Example:

```csharp
switch(toolName)
{
    case "search_files":
        ...
}
```

---

## Step 5

Implement any helper utilities.

---

# Recommended Folder Structure

```
Agent
│
├── Agent.cs
│
├── ToolRegistry.cs
│
├── ToolExecutor.cs
│
├── Tools
│     ├── FileToolUtils.cs
│     ├── HttpToolUtils.cs
│     ├── SearchToolUtils.cs
│     └── ...
│
├── Models
│
└── Prompts
```

---

# LLM Responsibilities

The LLM should decide:

- whether a tool is needed
- which tool to call
- arguments for the tool

The LLM should **not**:

- perform file operations itself
- invent tool results
- bypass available tools

If an appropriate tool exists, it should use it.

---

# Developer Responsibilities

Developers should ensure that:

- Tools are deterministic where practical.
- Side effects are intentional and documented.
- Tool descriptions remain accurate.
- Validation is comprehensive.
- Errors are user-friendly.
- Business logic stays out of the Agent.

---

# Future Extensions

This architecture is designed to support additional tools without modification to existing implementations.

Potential future tool categories include:

- File Management
  - delete_file
  - move_file
  - copy_file
  - rename_file
  - list_directory

- Search
  - search_files
  - grep_text

- Web
  - http_get
  - download_file

- System
  - current_datetime
  - environment_info

- Memory
  - save_memory
  - load_memory

- Code
  - execute_python
  - compile_project
  - run_tests

- Database
  - sql_query
  - sql_execute

Each new tool should follow the same architectural rules defined in this document.

---

# Core Principles Summary

- Agent orchestrates.
- ToolRegistry describes tools.
- ToolExecutor performs work.
- Utility classes provide reusable logic.
- Every tool validates inputs.
- Every tool catches exceptions.
- Every tool returns readable messages.
- Tool definitions contain no execution logic.
- Execution methods remain stateless.
- Utility classes remain tool-agnostic.
- All file access is sandboxed.
- New tools follow the same conventions without altering the architecture.
````

using System;
using System.Collections.Generic;
using System.Text;

namespace AgentLoop
{
    public static class ToolRegistry
    {
        public static readonly List<Tool> AllTools = new() { ReadFileTool, WriteFileTool };

        public static readonly Tool ReadFileTool = new Tool()
        {
            Function = new ToolDefinition()
            {
                Name = "read_file",
                Description = "Reads the contents of a file by name from the allowed working directory. Ignore this tool if there is no mention of files",
                Parameters = new ToolParameter()
                {
                    Properties = new Dictionary<string, ToolProperty>()
                    {
                        ["filename"] = new ToolProperty()
                        {
                            Type = "string",
                            Description = "The name of the file to read, e.g. notes.txt"
                        }
                    },
                    Required = new List<string> { "filename" }
                }
            }
        };

        public static readonly Tool WriteFileTool = new Tool()
        {
            Function = new ToolDefinition()
            {
                Name = "write_file",
                Description = "Writes text content to a file by name in the allowed working directory. " +
                      "Creates the file if it doesn't exist, or overwrites it if it does, unless append is true. " +
                      "Ignore this tool if there is no request to save, write, or create a file.",
                Parameters = new ToolParameter()
                {
                    Properties = new Dictionary<string, ToolProperty>()
                    {
                        ["filename"] = new ToolProperty()
                        {
                            Type = "string",
                            Description = "The name of the file to write, e.g. notes.txt"
                        },
                        ["content"] = new ToolProperty()
                        {
                            Type = "string",
                            Description = "The text content to write into the file."
                        },
                        ["append"] = new ToolProperty()
                        {
                            Type = "boolean",
                            Description = "If true, appends to the file instead of overwriting it. Defaults to false."
                        }
                    },
                    Required = new List<string> { "filename", "content" }
                }
            }
        };
    }
}

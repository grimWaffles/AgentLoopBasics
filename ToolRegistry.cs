using System;
using System.Collections.Generic;
using System.Text;

namespace AgentLoop
{
    public static class ToolRegistry
    {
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
    }
}

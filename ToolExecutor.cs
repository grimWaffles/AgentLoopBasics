using System;
using System.Collections.Generic;
using System.Text;

namespace AgentLoop
{
    static class FileToolUtils
    {
        public static readonly string AllowedDirectory =
            Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "agent_files"));

        /// <summary>
        /// Resolves a filename to a full path inside the allowed directory.
        /// Returns null if the resolved path escapes the allowed directory.
        /// </summary>
        public static string? ResolveSafePath(string filename)
        {
            if (string.IsNullOrWhiteSpace(filename))
                return null;

            // Reject rooted/absolute paths outright (e.g. "C:\secrets.txt", "/etc/passwd")
            if (Path.IsPathRooted(filename))
                return null;

            string fullPath = Path.GetFullPath(Path.Combine(AllowedDirectory, filename));

            // Ensure the resolved path is still inside AllowedDirectory (blocks "../" traversal)
            if (!fullPath.StartsWith(AllowedDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(fullPath, AllowedDirectory, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return fullPath;
        }
    }

    public static class ToolExecutor
    {
        public static async Task<string> ReadFileTool_Execute(string filename)
        {
            string? fullPath = FileToolUtils.ResolveSafePath(filename);

            if (fullPath is null)
                return "Error: invalid or disallowed file path.";

            if (!File.Exists(fullPath))
                return $"Error: file '{filename}' not found.";

            try
            {
                return await File.ReadAllTextAsync(fullPath);
            }
            catch (Exception ex)
            {
                return $"Error reading file: {ex.Message}";
            }
        }

        public static async Task<string> WriteFileTool_Execute(string filename, string content, bool append = false)
        {
            string? fullPath = FileToolUtils.ResolveSafePath(filename);

            if (fullPath is null)
                return await Task.FromResult("Error: invalid or disallowed file path.");

            const long maxContentBytes = 1_000_000; // 1 MB safety cap
            if (System.Text.Encoding.UTF8.GetByteCount(content) > maxContentBytes)
                return await Task.FromResult("Error: content exceeds the maximum allowed size (1 MB).");

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!); // ensure agent_files (or subfolder) exists

                if (append)
                {
                    await File.AppendAllTextAsync(fullPath, content);
                }
                else
                {
                    await File.WriteAllTextAsync(fullPath, content);
                }

                return await Task.FromResult($"Success: wrote {System.Text.Encoding.UTF8.GetByteCount(content)} bytes to '{filename}'.");
            }
            catch (Exception ex)
            {
                return await Task.FromResult($"Error writing file: {ex.Message}");
            }
        }
    }
}

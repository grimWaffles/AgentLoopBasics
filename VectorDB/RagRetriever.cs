using System;
using System.Collections.Generic;
using System.Text;

namespace AgentLoop.VectorDB
{
    /// <summary>
    /// The only entry point the agent loop should call.
    /// Orchestrates EmbeddingClient + RedisVectorStore. Returns plain strings —
    /// no dependency on Message/ChatRequestPayload types, so the agent loop
    /// stays the only place that knows about history shape.
    /// </summary>
    public static class RagRetriever
    {
        private const int TOP_K = 3;

        /// <summary>
        /// Given the raw user prompt, returns an augmented version with retrieved
        /// context prepended. If retrieval fails or finds nothing, returns the
        /// original prompt unchanged — RAG failure must never block the turn.
        /// </summary>
        public static async Task<string> AugmentPromptAsync(string userPrompt)
        {
            var queryEmbedding = await EmbeddingClient.GetEmbeddingAsync(userPrompt);
            if (queryEmbedding is null)
                return userPrompt;

            List<string> matches;
            try
            {
                matches = RedisVectorStore.QueryTopK(queryEmbedding, TOP_K);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Agent: Vector search failed ({ex.GetType().Name}) — continuing without context.");
                return userPrompt;
            }

            if (matches.Count == 0)
                return userPrompt;

            var context = string.Join("\n---\n", matches);

            return $"Relevant menu context:\n{context}\n\nUser question: {userPrompt}";
        }
    }
}

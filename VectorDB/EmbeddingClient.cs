using System.Text;
using System.Text.Json;

namespace AgentLoop.VectorDB
{
    /// <summary>
    /// Talks to Ollama's /api/embeddings endpoint only.
    /// Mirrors the existing HTTP layer's separation from SendChatRequest* — different
    /// endpoint, different payload shape, kept in its own class.
    /// </summary>
    public static class EmbeddingClient
    {
        private const string OLLAMA_EMBEDDINGS_URL = "http://localhost:11434/api/embeddings";
        private const string EMBEDDING_MODEL = "nomic-embed-text"; // must match dim used in RedisVectorStore

        private static readonly HttpClient _http = new();

        public static async Task<float[]?> GetEmbeddingAsync(string text)
        {
            try
            {
                var payload = new { model = EMBEDDING_MODEL, prompt = text };
                var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

                var response = await _http.PostAsync(OLLAMA_EMBEDDINGS_URL, content);
                response.EnsureSuccessStatusCode();

                var body = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(body);
                var embeddingArray = doc.RootElement.GetProperty("embedding");

                var result = new float[embeddingArray.GetArrayLength()];
                for (int i = 0; i < result.Length; i++)
                    result[i] = embeddingArray[i].GetSingle();

                return result;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Agent: Embedding request failed ({ex.GetType().Name}) — skipping retrieval for this turn.");
                return null; // caller must null-check, same convention as SendChatRequest*
            }
        }
    }
}

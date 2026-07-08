using System;
using System.Collections.Generic;
using System.Text;
using NRedisStack;
using NRedisStack.RedisStackCommands;
using NRedisStack.Search;
using NRedisStack.Search.Literals.Enums;
using StackExchange.Redis;

namespace AgentLoop.VectorDB
{
    /// <summary>
    /// Owns the Redis connection and raw vector I/O only.
    /// Does not know about Message, ChatRequestPayload, or the agent loop.
    /// </summary>
    public static class RedisVectorStore
    {
        // Update to your container's actual mapping, e.g. "localhost:6800"
        // or "redis-vector-db:6379" if the agent runs inside the same docker network.
        private const string REDIS_CONNECTION = "localhost:6800";
        private const string INDEX_NAME = "menu_idx";
        private const string KEY_PREFIX = "menu:";
        private const int EMBEDDING_DIM = 768; // matches nomic-embed-text; change if you use another model

        private static readonly Lazy<ConnectionMultiplexer> _connection =
            new(() => ConnectionMultiplexer.Connect(REDIS_CONNECTION));

        private static IDatabase Db => _connection.Value.GetDatabase();

        /// <summary>Creates the vector index if it doesn't already exist. Call once at startup.</summary>
        public static void EnsureIndexExists()
        {
            var ft = Db.FT();
            try
            {
                ft.Info(INDEX_NAME); // throws if missing
            }
            catch
            {
                var schema = new Schema()
                    .AddTextField("text")
                    .AddTagField("category")
                    .AddVectorField("embedding", Schema.VectorField.VectorAlgo.HNSW, new Dictionary<string, object>
                    {
                        ["TYPE"] = "FLOAT32",
                        ["DIM"] = EMBEDDING_DIM,
                        ["DISTANCE_METRIC"] = "COSINE"
                    });

                ft.Create(INDEX_NAME, new FTCreateParams()
                    .On(IndexDataType.HASH)
                    .Prefix(KEY_PREFIX), schema);
            }
        }

        /// <summary>Stores one chunk (e.g. a menu item) with its embedding.</summary>
        public static void UpsertChunk(string id, string text, string category, float[] embedding)
        {
            var key = $"{KEY_PREFIX}{id}";
            Db.HashSet(key, new HashEntry[]
            {
            new("text", text),
            new("category", category),
            new("embedding", FloatArrayToBytes(embedding))
            });
        }

        /// <summary>Returns the top-K most similar chunks' text, ordered by relevance.</summary>
        public static List<string> QueryTopK(float[] queryEmbedding, int k = 3)
        {
            var ft = Db.FT();
            var query = new Query($"*=>[KNN {k} @embedding $vec AS score]")
                .AddParam("vec", FloatArrayToBytes(queryEmbedding))
                .SetSortBy("score")
                .Dialect(2)
                .ReturnFields("text", "score")
                .Limit(0, k);

            var result = ft.Search(INDEX_NAME, query);

            var texts = new List<string>();
            foreach (var doc in result.Documents)
            {
                RedisValue text = doc["text"];
                if (text != new RedisValue()) texts.Add(text.ToString()!);
            }
            return texts;
        }

        private static byte[] FloatArrayToBytes(float[] floats)
        {
            var bytes = new byte[floats.Length * 4];
            Buffer.BlockCopy(floats, 0, bytes, 0, bytes.Length);
            return bytes;
        }
    }
}

using System.Runtime.InteropServices;
using Microsoft.Data.Sqlite;

namespace RagCitations.Core;

public sealed record StoredChunk(TextChunk Chunk, float[] Vector);

public sealed record ScoredChunk(TextChunk Chunk, double Score);

/// <summary>
/// Keeps chunks and their vectors in SQLite (vector as a float32 blob) and searches by cosine
/// similarity in memory. A linear scan is fast for a few thousand chunks.
/// </summary>
public sealed class SqliteVectorStore
{
    private readonly string _connectionString;
    private List<StoredChunk>? _cache;

    public SqliteVectorStore(string dbPath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(dbPath));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // Pooling off: the file is released as soon as each connection closes.
        _connectionString = new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString();
        Execute("""
            CREATE TABLE IF NOT EXISTS chunks (
                id INTEGER PRIMARY KEY,
                file TEXT NOT NULL,
                section TEXT NOT NULL,
                position INTEGER NOT NULL,
                text TEXT NOT NULL,
                embedding BLOB NOT NULL
            );
            CREATE TABLE IF NOT EXISTS meta (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );
            """);
    }

    /// <summary>Replaces the whole index and records which embedding model produced it.</summary>
    public void ReplaceAll(IReadOnlyList<StoredChunk> items, string embeddingModel)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        using (var clear = connection.CreateCommand())
        {
            clear.CommandText = "DELETE FROM chunks; DELETE FROM meta;";
            clear.ExecuteNonQuery();
        }

        using (var insert = connection.CreateCommand())
        {
            insert.CommandText = """
                INSERT INTO chunks (file, section, position, text, embedding)
                VALUES ($file, $section, $position, $text, $embedding)
                """;
            var file = insert.Parameters.Add("$file", SqliteType.Text);
            var section = insert.Parameters.Add("$section", SqliteType.Text);
            var position = insert.Parameters.Add("$position", SqliteType.Integer);
            var text = insert.Parameters.Add("$text", SqliteType.Text);
            var embedding = insert.Parameters.Add("$embedding", SqliteType.Blob);

            foreach (var item in items)
            {
                file.Value = item.Chunk.File;
                section.Value = item.Chunk.Section;
                position.Value = item.Chunk.Position;
                text.Value = item.Chunk.Text;
                embedding.Value = MemoryMarshal.AsBytes(item.Vector.AsSpan()).ToArray();
                insert.ExecuteNonQuery();
            }
        }

        using (var meta = connection.CreateCommand())
        {
            meta.CommandText = "INSERT INTO meta (key, value) VALUES ('embedding_model', $model)";
            meta.Parameters.AddWithValue("$model", embeddingModel);
            meta.ExecuteNonQuery();
        }

        transaction.Commit();
        _cache = items.ToList();
    }

    public string? GetEmbeddingModel()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM meta WHERE key = 'embedding_model'";
        return command.ExecuteScalar() as string;
    }

    public IReadOnlyList<StoredChunk> LoadAll()
    {
        if (_cache is not null)
        {
            return _cache;
        }

        var items = new List<StoredChunk>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT file, section, position, text, embedding FROM chunks ORDER BY id";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var chunk = new TextChunk(reader.GetString(0), reader.GetString(1), reader.GetInt32(2), reader.GetString(3));
            var vector = MemoryMarshal.Cast<byte, float>((byte[])reader.GetValue(4)).ToArray();
            items.Add(new StoredChunk(chunk, vector));
        }

        _cache = items;
        return items;
    }

    public List<ScoredChunk> Search(ReadOnlySpan<float> query, int topK)
    {
        var scored = new List<ScoredChunk>();
        foreach (var item in LoadAll())
        {
            scored.Add(new ScoredChunk(item.Chunk, CosineSimilarity(query, item.Vector)));
        }

        return scored.OrderByDescending(s => s.Score).Take(topK).ToList();
    }

    public static double CosineSimilarity(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        if (a.Length != b.Length)
        {
            throw new InvalidOperationException(
                $"Vetores com dimensões diferentes ({a.Length} e {b.Length}). Rode a ingestão de novo.");
        }

        double dot = 0, normA = 0, normB = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }

        return normA == 0 || normB == 0 ? 0 : dot / (Math.Sqrt(normA) * Math.Sqrt(normB));
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private void Execute(string sql)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}

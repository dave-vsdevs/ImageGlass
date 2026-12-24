/*
ImageGlass - A Fast, Seamless Photo Viewer
Copyright (C) 2010 - 2027 DUONG DIEU PHAP
Project homepage: https://imageglass.org

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program.  If not, see <https://www.gnu.org/licenses/>.
*/
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MySqlConnector;

namespace ImageGlass.Common.MysqlTags;


/// <summary>
/// AOT-safe MySQL access for the photo-tagging database. Uses parameterized commands only.
/// </summary>
public sealed class MysqlTagDbClient
{
    private static readonly string[] SENTINEL_TAGS =
    [
        "[No Face Detected]",
        "[No Objects Detected]",
    ];

    private readonly MysqlTagPanelConfig _config;


    public MysqlTagDbClient(MysqlTagPanelConfig config)
    {
        _config = config;
    }


    /// <summary>
    /// Opens a connection and returns the server version string.
    /// </summary>
    public async Task<string> TestConnectionAsync(CancellationToken ct)
    {
        await using var conn = await OpenAsync(ct).ConfigureAwait(false);
        return conn.ServerVersion;
    }


    /// <summary>
    /// Detects which tagging tables exist in the current database.
    /// </summary>
    public async Task<MysqlTagSchemaInfo> ProbeSchemaAsync(CancellationToken ct)
    {
        await using var conn = await OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT TABLE_NAME
            FROM information_schema.tables
            WHERE TABLE_SCHEMA = DATABASE()
              AND TABLE_NAME IN ('files', 'tags', 'ollama_tags', 'ollama_captions')
            """;

        var hasFiles = false;
        var hasTags = false;
        var hasOllamaTags = false;
        var hasOllamaCaptions = false;

        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var name = reader.GetString(0);
            if (name.Equals("files", StringComparison.OrdinalIgnoreCase)) hasFiles = true;
            else if (name.Equals("tags", StringComparison.OrdinalIgnoreCase)) hasTags = true;
            else if (name.Equals("ollama_tags", StringComparison.OrdinalIgnoreCase)) hasOllamaTags = true;
            else if (name.Equals("ollama_captions", StringComparison.OrdinalIgnoreCase)) hasOllamaCaptions = true;
        }

        return new MysqlTagSchemaInfo(hasFiles && hasTags, hasOllamaTags, hasOllamaCaptions);
    }


    /// <summary>
    /// Loads tags and photo counts for the selected source.
    /// </summary>
    public async Task<IReadOnlyList<MysqlTagCount>> GetTagCountsAsync(
        MysqlTagSource source, MysqlTagSchemaInfo schema, double minScore, CancellationToken ct)
    {
        var useVision = source is MysqlTagSource.GoogleVision or MysqlTagSource.Both && schema.HasTags;
        var useOllama = source is MysqlTagSource.Ollama or MysqlTagSource.Both && schema.HasOllamaTags;
        if (!useVision && !useOllama) return [];

        await using var conn = await OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.Parameters.AddWithValue("@version", _config.Version);
        cmd.Parameters.AddWithValue("@prefix", _config.SharePrefix);
        cmd.Parameters.AddWithValue("@minScore", minScore);
        AddSentinelParameters(cmd);

        if (useVision && useOllama)
        {
            cmd.CommandText = $"""
                SELECT tag, COUNT(DISTINCT file_id) AS photo_count
                FROM (
                    SELECT t.file_id, t.tag
                    FROM tags t
                    INNER JOIN files f ON f.id = t.file_id
                    WHERE t.version = @version AND f.version = @version AND f.prefix = @prefix
                      AND t.score >= @minScore
                      AND t.tag NOT IN ({SentinelPlaceholders()})
                    UNION
                    SELECT ot.file_id, ot.tag
                    FROM ollama_tags ot
                    INNER JOIN files f ON f.id = ot.file_id
                    WHERE ot.version = @version AND f.version = @version AND f.prefix = @prefix
                      AND ot.tag NOT IN ({SentinelPlaceholders()})
                ) src
                GROUP BY tag
                ORDER BY tag
                """;
        }
        else if (useVision)
        {
            cmd.CommandText = $"""
                SELECT t.tag, COUNT(DISTINCT t.file_id) AS photo_count
                FROM tags t
                INNER JOIN files f ON f.id = t.file_id
                WHERE t.version = @version AND f.version = @version AND f.prefix = @prefix
                  AND t.score >= @minScore
                  AND t.tag NOT IN ({SentinelPlaceholders()})
                GROUP BY t.tag
                ORDER BY t.tag
                """;
        }
        else
        {
            cmd.CommandText = $"""
                SELECT ot.tag, COUNT(DISTINCT ot.file_id) AS photo_count
                FROM ollama_tags ot
                INNER JOIN files f ON f.id = ot.file_id
                WHERE ot.version = @version AND f.version = @version AND f.prefix = @prefix
                  AND ot.tag NOT IN ({SentinelPlaceholders()})
                GROUP BY ot.tag
                ORDER BY ot.tag
                """;
        }

        var results = new List<MysqlTagCount>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            results.Add(new MysqlTagCount(reader.GetString(0), reader.GetInt32(1)));
        }

        return results;
    }


    /// <summary>
    /// Finds photos matching the selected tags, sorted by capture time (nulls last).
    /// </summary>
    public async Task<MysqlTagPhotoQueryResult> QueryPhotosAsync(
        IReadOnlyList<string> tags,
        MysqlTagSource source,
        MysqlTagMatchMode matchMode,
        MysqlTagSchemaInfo schema,
        double minScore,
        int limit,
        CancellationToken ct)
    {
        if (tags.Count == 0) return new MysqlTagPhotoQueryResult([], 0, limit);

        var useVision = source is MysqlTagSource.GoogleVision or MysqlTagSource.Both && schema.HasTags;
        var useOllama = source is MysqlTagSource.Ollama or MysqlTagSource.Both && schema.HasOllamaTags;
        if (!useVision && !useOllama) return new MysqlTagPhotoQueryResult([], 0, limit);

        await using var conn = await OpenAsync(ct).ConfigureAwait(false);

        var matchSql = BuildMatchSql(tags, useVision, useOllama, matchMode);
        var total = await CountMatchesAsync(conn, matchSql, tags, minScore, ct).ConfigureAwait(false);

        await using var cmd = conn.CreateCommand();
        cmd.Parameters.AddWithValue("@version", _config.Version);
        cmd.Parameters.AddWithValue("@prefix", _config.SharePrefix);
        cmd.Parameters.AddWithValue("@minScore", minScore);
        cmd.Parameters.AddWithValue("@limit", Math.Max(1, limit));
        AddTagParameters(cmd, tags);
        cmd.CommandText = $"""
            SELECT f.prefix, f.file, f.capture_time
            FROM files f
            WHERE f.version = @version AND f.prefix = @prefix
              AND {matchSql}
            ORDER BY (f.capture_time IS NULL), f.capture_time, f.file
            LIMIT @limit
            """;

        var files = new List<MysqlTaggedFile>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            DateTime? capture = reader.IsDBNull(2) ? null : reader.GetDateTime(2);
            files.Add(new MysqlTaggedFile(reader.GetString(0), reader.GetString(1), capture));
        }

        return new MysqlTagPhotoQueryResult(files, total, limit);
    }


    /// <summary>
    /// Loads tags and captions for one photo identified by prefix + relative-path hash.
    /// </summary>
    public async Task<MysqlCurrentPhotoTags> GetCurrentPhotoTagsAsync(
        string fileNameHash, MysqlTagSchemaInfo schema, double minScore, CancellationToken ct)
    {
        await using var conn = await OpenAsync(ct).ConfigureAwait(false);

        int? fileId = null;
        await using (var idCmd = conn.CreateCommand())
        {
            idCmd.CommandText = """
                SELECT id FROM files
                WHERE prefix = @prefix AND file_name_hash = @hash AND version = @version
                LIMIT 1
                """;
            idCmd.Parameters.AddWithValue("@prefix", _config.SharePrefix);
            idCmd.Parameters.AddWithValue("@hash", fileNameHash);
            idCmd.Parameters.AddWithValue("@version", _config.Version);

            var scalar = await idCmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
            if (scalar is not null and not DBNull) fileId = Convert.ToInt32(scalar);
        }

        if (fileId is null)
        {
            return new MysqlCurrentPhotoTags([], [], [], false);
        }

        var vision = schema.HasTags
            ? await ReadVisionTagsAsync(conn, fileId.Value, minScore, ct).ConfigureAwait(false)
            : [];
        var ollama = schema.HasOllamaTags
            ? await ReadOllamaTagsAsync(conn, fileId.Value, ct).ConfigureAwait(false)
            : [];
        var captions = schema.HasOllamaCaptions
            ? await ReadCaptionsAsync(conn, fileId.Value, ct).ConfigureAwait(false)
            : [];

        return new MysqlCurrentPhotoTags(vision, ollama, captions, true);
    }


    private async Task<MySqlConnection> OpenAsync(CancellationToken ct)
    {
        var builder = new MySqlConnectionStringBuilder
        {
            Server = _config.Host,
            Port = _config.Port,
            Database = _config.Database,
            UserID = _config.User,
            Password = _config.Password,
            DefaultCommandTimeout = 30,
            ConnectionTimeout = 10,
        };

        var conn = new MySqlConnection(builder.ConnectionString);
        await conn.OpenAsync(ct).ConfigureAwait(false);
        return conn;
    }


    private async Task<int> CountMatchesAsync(
        MySqlConnection conn, string matchSql, IReadOnlyList<string> tags, double minScore, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Parameters.AddWithValue("@version", _config.Version);
        cmd.Parameters.AddWithValue("@prefix", _config.SharePrefix);
        cmd.Parameters.AddWithValue("@minScore", minScore);
        AddTagParameters(cmd, tags);
        cmd.CommandText = $"""
            SELECT COUNT(*)
            FROM files f
            WHERE f.version = @version AND f.prefix = @prefix
              AND {matchSql}
            """;

        var scalar = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
        return Convert.ToInt32(scalar);
    }


    private string BuildMatchSql(
        IReadOnlyList<string> tags, bool useVision, bool useOllama, MysqlTagMatchMode matchMode)
    {
        string PredFor(string placeholder)
        {
            var visionPred = "EXISTS (SELECT 1 FROM tags t WHERE t.file_id = f.id AND t.version = @version AND t.score >= @minScore AND t.tag = "
                + placeholder + ")";
            var ollamaPred = "EXISTS (SELECT 1 FROM ollama_tags ot WHERE ot.file_id = f.id AND ot.version = @version AND ot.tag = "
                + placeholder + ")";

            if (useVision && useOllama) return "(" + visionPred + " OR " + ollamaPred + ")";
            if (useVision) return visionPred;
            return ollamaPred;
        }

        if (matchMode == MysqlTagMatchMode.Any)
        {
            var parts = new List<string>(tags.Count);
            for (var i = 0; i < tags.Count; i++) parts.Add(PredFor($"@tag{i}"));
            return "(" + string.Join(" OR ", parts) + ")";
        }

        var allParts = new List<string>(tags.Count);
        for (var i = 0; i < tags.Count; i++) allParts.Add(PredFor($"@tag{i}"));
        return "(" + string.Join(" AND ", allParts) + ")";
    }


    private async Task<List<string>> ReadVisionTagsAsync(
        MySqlConnection conn, int fileId, double minScore, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT tag FROM tags
            WHERE file_id = @fileId AND version = @version AND score >= @minScore
              AND tag NOT IN ({SentinelPlaceholders()})
            ORDER BY score DESC, tag
            """;
        cmd.Parameters.AddWithValue("@fileId", fileId);
        cmd.Parameters.AddWithValue("@version", _config.Version);
        cmd.Parameters.AddWithValue("@minScore", minScore);
        AddSentinelParameters(cmd);

        var tags = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            tags.Add(reader.GetString(0));
        }

        return tags;
    }


    private async Task<List<MysqlOllamaTag>> ReadOllamaTagsAsync(
        MySqlConnection conn, int fileId, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT tag, model FROM ollama_tags
            WHERE file_id = @fileId AND version = @version
              AND tag NOT IN ({SentinelPlaceholders()})
            ORDER BY model, tag
            """;
        cmd.Parameters.AddWithValue("@fileId", fileId);
        cmd.Parameters.AddWithValue("@version", _config.Version);
        AddSentinelParameters(cmd);

        var tags = new List<MysqlOllamaTag>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            tags.Add(new MysqlOllamaTag(reader.GetString(0), reader.GetString(1)));
        }

        return tags;
    }


    private async Task<List<MysqlOllamaCaption>> ReadCaptionsAsync(
        MySqlConnection conn, int fileId, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT caption, model FROM ollama_captions
            WHERE file_id = @fileId AND version = @version
            ORDER BY model
            """;
        cmd.Parameters.AddWithValue("@fileId", fileId);
        cmd.Parameters.AddWithValue("@version", _config.Version);

        var captions = new List<MysqlOllamaCaption>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            captions.Add(new MysqlOllamaCaption(reader.GetString(0), reader.GetString(1)));
        }

        return captions;
    }


    private static void AddSentinelParameters(MySqlCommand cmd)
    {
        for (var i = 0; i < SENTINEL_TAGS.Length; i++)
        {
            cmd.Parameters.AddWithValue($"@sentinel{i}", SENTINEL_TAGS[i]);
        }
    }


    private static string SentinelPlaceholders()
    {
        var parts = new string[SENTINEL_TAGS.Length];
        for (var i = 0; i < SENTINEL_TAGS.Length; i++) parts[i] = $"@sentinel{i}";
        return string.Join(", ", parts);
    }


    private static void AddTagParameters(MySqlCommand cmd, IReadOnlyList<string> tags)
    {
        for (var i = 0; i < tags.Count; i++)
        {
            cmd.Parameters.AddWithValue($"@tag{i}", tags[i]);
        }
    }
}

using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace YomiGassen.Infrastructure;

public sealed record ImportResult(int Inserted, int Updated, int Deleted, int Unchanged);

/// <summary>Sincroniza una categoría de words con COPY sobre una tabla temporal y un upsert.</summary>
public static class WordImportStore
{
    /// <summary>¿Hay ya palabras de esa categoría? Aplica antes las migraciones pendientes.</summary>
    public static async Task<bool> HasWordsAsync(string connectionString, string category, CancellationToken ct = default)
    {
        await using var db = YomiDbContext.Create(connectionString);
        await db.Database.MigrateAsync(ct);
        return await db.Words.AnyAsync(w => w.Category == category, ct);
    }

    public static async Task<ImportResult> SyncAsync(
        string connectionString, string category, IReadOnlyCollection<WordRow> words, CancellationToken ct = default)
    {
        if (words.Count == 0)
        {
            throw new InvalidOperationException("La importación está vacía; se cancela para no borrar las palabras existentes.");
        }

        await using (var db = YomiDbContext.Create(connectionString))
        {
            await db.Database.MigrateAsync(ct);
        }

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await ExecuteAsync("""
            create temp table words_import (
              id int primary key, surface text not null, readings text[] not null,
              meaning_en text, level smallint not null, frequency int
            ) on commit drop
            """);

        await using (var writer = await connection.BeginBinaryImportAsync(
            "copy words_import (id, surface, readings, meaning_en, level, frequency) from stdin (format binary)", ct))
        {
            foreach (var word in words)
            {
                await writer.StartRowAsync(ct);
                await writer.WriteAsync(word.Id, NpgsqlDbType.Integer, ct);
                await writer.WriteAsync(word.Surface, NpgsqlDbType.Text, ct);
                await writer.WriteAsync(word.Readings, NpgsqlDbType.Array | NpgsqlDbType.Text, ct);
                await WriteNullableAsync(writer, word.MeaningEn, NpgsqlDbType.Text);
                await writer.WriteAsync(word.Level, NpgsqlDbType.Smallint, ct);
                await WriteNullableAsync(writer, word.Frequency, NpgsqlDbType.Integer);
            }

            await writer.CompleteAsync(ct);
        }

        var deleted = await ExecuteAsync(
            "delete from words w where w.category = @category and not exists (select from words_import i where i.id = w.id)");

        var updated = await ExecuteAsync("""
            update words w
            set surface = i.surface, readings = i.readings, meaning_en = i.meaning_en,
                category = @category, level = i.level, frequency = i.frequency
            from words_import i
            where i.id = w.id
              and (w.surface, w.readings, w.meaning_en, w.category, w.level, w.frequency)
                  is distinct from (i.surface, i.readings, i.meaning_en, @category, i.level, i.frequency)
            """);

        var inserted = await ExecuteAsync("""
            insert into words (id, surface, readings, meaning_en, category, level, frequency)
            select id, surface, readings, meaning_en, @category, level, frequency from words_import
            on conflict (id) do nothing
            """);

        await transaction.CommitAsync(ct);
        return new(inserted, updated, deleted, words.Count - inserted - updated);

        async Task<int> ExecuteAsync(string sql)
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            if (sql.Contains("@category", StringComparison.Ordinal))
            {
                command.Parameters.AddWithValue("category", NpgsqlDbType.Text, category);
            }

            return await command.ExecuteNonQueryAsync(ct);
        }

        async Task WriteNullableAsync<T>(NpgsqlBinaryImporter writer, T? value, NpgsqlDbType type)
        {
            if (value is null)
            {
                await writer.WriteNullAsync(ct);
            }
            else
            {
                await writer.WriteAsync(value, type, ct);
            }
        }
    }
}

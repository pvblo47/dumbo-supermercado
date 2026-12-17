using Dumbo.Application.Reports;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Dumbo.Infrastructure.Persistence;

/// <summary>Builds a report cut and publishes it complete or not at all.</summary>
public sealed class ReportPublisher(ReportSource source, IConfiguration configuration, TimeProvider clock,
    ILogger<ReportPublisher> logger)
{
    /// <param name="manual">Cut at this moment instead of waiting for the daily one.</param>
    /// <returns>Whether a cut was published. False when the latest one is still current.</returns>
    public async Task<bool> PublishAsync(bool manual, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(configuration.GetConnectionString("Reports"));
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        // A manual and a scheduled run may coincide: the second one waits and sees the first one's cut.
        await Command("SELECT pg_advisory_xact_lock(hashtext('reportes.cortes'))").ExecuteNonQueryAsync(cancellationToken);

        var now = clock.GetUtcNow().UtcDateTime;
        var last = await Command("SELECT max(hasta) FROM reportes.cortes").ExecuteScalarAsync(cancellationToken) as DateTime?;
        if ((manual ? now : ReportSchedule.PendingCutoff(now, last)) is not { } cutoff) return false;

        var equivalences = new Dictionary<int, int>();
        await using (var reader = await Command("SELECT producto_id, canonico_id FROM reportes.equivalencias")
            .ExecuteReaderAsync(cancellationToken))
            while (await reader.ReadAsync(cancellationToken))
                equivalences.Add(reader.GetInt32(0), reader.GetInt32(1));

        var snapshot = await source.ReadAsync(cutoff, cancellationToken);
        var sales = ReportConsolidation.Consolidate(snapshot, equivalences);

        var id = (int)(await Command("""
            INSERT INTO reportes.cortes (hasta, stock_al, published_at, pedidos_reportados, importe_reportado,
                pedidos_excluidos, importe_excluido, pedidos_sin_fecha, importe_sin_fecha)
            VALUES ($1, $2, clock_timestamp(), $3, $4, $5, $6, $7, $8) RETURNING id
            """, cutoff, now, sales.Reported.Orders, sales.Reported.Amount, sales.ExcludedTotals.Orders,
            sales.ExcludedTotals.Amount, snapshot.PaidWithoutDate.Orders, snapshot.PaidWithoutDate.Amount)
            .ExecuteScalarAsync(cancellationToken))!;

        await CopyAsync("ventas_linea (corte_id, pedido_id, dia, producto_id, nombre, categoria, unidades, importe)",
            sales.Lines.Select(line => new object[]
                { id, line.OrderId, line.Day, line.ProductId, line.Name, line.Category, line.Units, line.Amount }));
        await CopyAsync("stock_categoria (corte_id, categoria, unidad, stock)",
            sales.Stock.Select(stock => new object[] { id, stock.Category, stock.Unit, stock.Stock }));
        await CopyAsync("exclusiones (corte_id, pedido_id, dia, importe, motivos)",
            sales.Excluded.Select(order => new object[] { id, order.OrderId, order.Day, order.Amount, order.Reasons.ToArray() }));

        // Every cut holds the whole sales history, so earlier copies are redundant. Their totals and stock remain.
        await Command("DELETE FROM reportes.ventas_linea WHERE corte_id <> $1", id).ExecuteNonQueryAsync(cancellationToken);
        await Command("DELETE FROM reportes.exclusiones WHERE corte_id <> $1", id).ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation(
            "Corte {Id} publicado hasta {Cutoff:u}. Reportado {Reported}, excluido {Excluded}, pagado sin fecha {Undated}, no pagados {Unpaid}.",
            id, cutoff, sales.Reported, sales.ExcludedTotals, snapshot.PaidWithoutDate, snapshot.UnpaidOrdersByState);
        return true;

        NpgsqlCommand Command(string sql, params object[] values)
        {
            var command = new NpgsqlCommand(sql, connection, transaction) { CommandTimeout = 60 };
            foreach (var value in values) command.Parameters.Add(new() { Value = value });
            return command;
        }

        async Task CopyAsync(string target, IEnumerable<object[]> rows)
        {
            await using var import = await connection.BeginBinaryImportAsync(
                $"COPY reportes.{target} FROM STDIN (FORMAT BINARY)", cancellationToken);
            foreach (var row in rows) await import.WriteRowAsync(cancellationToken, row);
            await import.CompleteAsync(cancellationToken);
        }
    }
}

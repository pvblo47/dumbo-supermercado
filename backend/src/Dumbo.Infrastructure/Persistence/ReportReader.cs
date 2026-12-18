using System.Text.Json;
using Dumbo.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;

namespace Dumbo.Infrastructure.Persistence;

internal sealed class ReportReader(IConfiguration configuration, ILogger<ReportReader> logger) : IReportReader
{
    // Cada consulta ve un único corte publicado, incluso si el worker publica otro en paralelo.
    private const string Latest = """
        WITH latest AS (
            SELECT id, published_at FROM reportes.cortes
            WHERE published_at IS NOT NULL ORDER BY published_at DESC, id DESC LIMIT 1
        ),
        """;

    private const string Sales = """
        checked_rows AS (
            -- Validar el pedido completo antes de filtrar, incluso si el defecto está en otra categoría.
            SELECT s.*, bool_and((pedido_id IS NOT NULL AND dia IS NOT NULL AND producto_id > 0
                AND trim(nombre) <> '' AND trim(categoria) <> '' AND unidades > 0
                AND importe >= 0 AND importe < 'Infinity'::numeric) IS TRUE) OVER pedido
                AND min(dia) OVER pedido = max(dia) OVER pedido AS valid
            FROM reportes.ventas_linea s JOIN latest l ON l.id = s.corte_id
            WINDOW pedido AS (PARTITION BY pedido_id)
        ),
        sales AS (
            SELECT s.* FROM checked_rows s
            WHERE valid AND (@from_date IS NULL OR s.dia >= @from_date)
              AND (@to_date IS NULL OR s.dia <= @to_date)
              AND (@category IS NULL OR s.categoria = @category)
        ),
        """;

    private const string Summary = """
        orders AS (
            SELECT pedido_id, dia, sum(importe) AS amount, sum(unidades) AS units
            FROM sales GROUP BY pedido_id, dia
        ),
        daily AS (SELECT dia, count(*) AS pedidos FROM orders GROUP BY dia),
        -- El pedido se excluye completo, así que no depende de la categoría consultada.
        excluded AS (
            SELECT e.importe, e.motivos[1] AS motivo
            FROM reportes.exclusiones e JOIN latest l ON l.id = e.corte_id
            WHERE (@from_date IS NULL OR e.dia >= @from_date)
              AND (@to_date IS NULL OR e.dia <= @to_date)
        ),
        result AS (
            SELECT jsonb_build_object(
                'ventas', sum(amount), 'pedidos', count(*),
                'ticketPromedio', round(avg(amount), 2),
                'unidadesPromedio', round(avg(units), 2),
                'pedidosPorDia', (SELECT jsonb_agg(d ORDER BY dia) FROM daily d)
            ) AS data FROM orders HAVING count(*) > 0
        )
        """;

    private const string Products = """
        ranking AS (
            SELECT producto_id AS "productoId", min(nombre) AS nombre, sum(unidades) AS unidades
            FROM sales GROUP BY producto_id
        ),
        result AS (SELECT jsonb_agg(r ORDER BY unidades DESC, nombre, "productoId") AS data FROM ranking r)
        """;

    private const string Categories = """
        ranking AS (
            SELECT categoria, sum(unidades) AS unidades FROM sales
            GROUP BY categoria ORDER BY unidades DESC, categoria LIMIT 5
        ),
        result AS (SELECT jsonb_agg(r ORDER BY unidades DESC, categoria) AS data FROM ranking r)
        """;

    private const string Stock = """
        checked_rows AS (
            SELECT s.*, (trim(categoria) <> '' AND trim(unidad) <> '' AND stock >= 0) IS TRUE AS valid
            FROM reportes.stock_categoria s JOIN latest l ON l.id = s.corte_id
        ),
        inventory AS (
            SELECT categoria, unidad, sum(stock) AS stock FROM checked_rows
            WHERE valid AND (@category IS NULL OR categoria = @category)
            GROUP BY categoria, unidad
        ),
        result AS (SELECT jsonb_agg(i ORDER BY categoria, unidad) AS data FROM inventory i)
        """;

    // Los pedidos sin fecha de pago no pertenecen a ningún período y se informan siempre.
    private const string Exclusions = """
        'exclusiones', (SELECT jsonb_build_object(
            'pedidos', count(*), 'importe', coalesce(sum(importe), 0),
            'motivos', (SELECT coalesce(jsonb_agg(m ORDER BY pedidos DESC, motivo), '[]')
                FROM (SELECT motivo, count(*) AS pedidos FROM excluded GROUP BY motivo) m),
            'pedidosSinFecha', coalesce((SELECT c.pedidos_sin_fecha FROM reportes.cortes c JOIN latest l ON l.id = c.id), 0),
            'importeSinFecha', coalesce((SELECT c.importe_sin_fecha FROM reportes.cortes c JOIN latest l ON l.id = c.id), 0)
        ) FROM excluded),
        """;

    private static string Response(string extra) => $"""
        SELECT jsonb_build_object(
            {extra}
            'corte', (SELECT published_at FROM latest),
            'filasInvalidasDelCorte', (SELECT count(*) FROM checked_rows WHERE NOT valid),
            'sinDatos', data IS NULL,
            'mensaje', CASE WHEN data IS NULL THEN 'Sin datos para el período seleccionado' END,
            'datos', data
        )::text FROM (SELECT (SELECT data FROM result) AS data) payload
        """;

    public async Task<JsonElement?> ReadAsync(ReportKind kind, DateOnly? from, DateOnly? to,
        string? category, CancellationToken cancellationToken)
    {
        var connectionString = configuration.GetConnectionString("Reports");
        if (string.IsNullOrWhiteSpace(connectionString)) return null;

        var query = kind switch
        {
            ReportKind.Summary => Sales + Summary,
            ReportKind.Products => Sales + Products,
            ReportKind.Categories => Sales + Categories,
            ReportKind.Stock => Stock,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        try
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand(Latest + query + "\n" + Response(kind == ReportKind.Summary ? Exclusions : ""), connection);
            command.Parameters.AddWithValue("category", NpgsqlDbType.Text, (object?)category ?? DBNull.Value);
            if (kind != ReportKind.Stock)
            {
                command.Parameters.AddWithValue("from_date", NpgsqlDbType.Date, (object?)from ?? DBNull.Value);
                command.Parameters.AddWithValue("to_date", NpgsqlDbType.Date, (object?)to ?? DBNull.Value);
            }
            var json = (string)(await command.ExecuteScalarAsync(cancellationToken))!;
            return JsonSerializer.Deserialize<JsonElement>(json);
        }
        catch (NpgsqlException error) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError("Consulta de reportes {Kind} fallida. SQLSTATE {State}", kind, error.SqlState);
            return null;
        }
    }
}

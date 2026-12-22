using System.Globalization;
using Flux.Application.Ports;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Flux.Infrastructure.Cadas;

/// <summary>
/// Чтение DmdkCode пакетов по Number. Только SELECT.
/// </summary>
public sealed class CadasDiamondPacketCodes : IDiamondPacketCodes
{
    private const string DiamondPacketTable = "[dmdk].[DiamondPacket]";
    private readonly string _connectionString;

    /// <summary>Создаёт чтение с строкой ConnectionStrings:CadasDb.</summary>
    public CadasDiamondPacketCodes(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("CadasDb")
            ?? throw new InvalidOperationException("ConnectionStrings:CadasDb не задан.");
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, string?>> GetDmdkCodesAsync(
        IReadOnlyCollection<string> numbers,
        CancellationToken cancellationToken = default)
    {
        var wanted = numbers
            .Select(x => x.Trim())
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var found = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (wanted.Count == 0)
        {
            return found;
        }

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        for (var offset = 0; offset < wanted.Count; offset += 200)
        {
            var chunk = wanted.Skip(offset).Take(200).ToList();
            await ReadChunkAsync(connection, chunk, found, cancellationToken);
        }

        return found;
    }

    private static async Task ReadChunkAsync(
        SqlConnection connection,
        IReadOnlyList<string> chunk,
        Dictionary<string, string?> found,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        var names = new string[chunk.Count];
        for (var i = 0; i < chunk.Count; i++)
        {
            names[i] = "@n" + i.ToString(CultureInfo.InvariantCulture);
            cmd.Parameters.AddWithValue(names[i], chunk[i]);
        }

        cmd.CommandText = $"""
            SELECT LTRIM(RTRIM(CONVERT(nvarchar(64), Number))),
                   LTRIM(RTRIM(DmdkCode))
            FROM {DiamondPacketTable}
            WHERE LTRIM(RTRIM(CONVERT(nvarchar(64), Number))) IN ({string.Join(", ", names)})
            """;
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var number = reader.IsDBNull(0) ? null : reader.GetString(0);
            if (string.IsNullOrWhiteSpace(number))
            {
                continue;
            }

            var code = reader.IsDBNull(1) ? null : reader.GetString(1);
            found[number] = string.IsNullOrWhiteSpace(code) ? null : code;
        }
    }
}

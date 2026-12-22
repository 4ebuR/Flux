using System.Data;
using System.Globalization;
using Flux.Application.LotLoad;
using Flux.Application.Ports;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Flux.Infrastructure.Cadas;

/// <summary>
/// Чтение и запись dmdk.DiamondPacket.
/// </summary>
public sealed class CadasDiamondPacket : ICadasDiamondPacket
{
    private const string Table = "[dmdk].[DiamondPacket]";
    private readonly string _connectionString;

    /// <summary>Создаёт доступ с строкой ConnectionStrings:CadasDb.</summary>
    public CadasDiamondPacket(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("CadasDb")
            ?? throw new InvalidOperationException("ConnectionStrings:CadasDb не задан.");
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, string?>> GetDmdkCodesAsync(
        IReadOnlyCollection<string> numbers,
        CancellationToken cancellationToken = default)
    {
        var wanted = new Dictionary<int, string>();
        foreach (var text in numbers)
        {
            if (TryNumber(text, out var number))
            {
                wanted[number] = NumberKey(number);
            }
        }

        var found = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (wanted.Count == 0)
        {
            return found;
        }

        var ids = wanted.Keys.ToList();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        for (var offset = 0; offset < ids.Count; offset += 200)
        {
            var chunk = ids.Skip(offset).Take(200).ToList();
            await ReadChunkAsync(connection, chunk, found, cancellationToken);
        }

        return found;
    }

    /// <summary>Создаёт пакет или дописывает ИНП в уже открытое соединение.</summary>
    public async Task UpsertAsync(
        SqlConnection connection,
        Guid lotGuid,
        LotLoadPacketSnapshot packet,
        CancellationToken cancellationToken = default)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = $"""
            IF EXISTS (SELECT 1 FROM {Table} WHERE DiamondPacketGUID = @id)
            BEGIN
                UPDATE {Table}
                SET DmdkCode = COALESCE(@inp, DmdkCode),
                    Weight = @weight,
                    UsedWeight = @used,
                    DmdkLastError = CASE WHEN @inp IS NULL THEN @err ELSE NULL END,
                    DmdkSyncState = CASE
                        WHEN @inp IS NOT NULL THEN 100
                        WHEN @err IS NOT NULL THEN 200
                        ELSE DmdkSyncState
                    END
                WHERE DiamondPacketGUID = @id
            END
            ELSE
            BEGIN
                INSERT INTO {Table}
                    (DiamondPacketGUID, DiamondLotGUID, Name, Number, Weight, UsedWeight, Qty,
                     DmdkCode, DmdkLastError, DmdkSyncState, GoodTypeID, OwnershipID, PositionCode)
                VALUES
                    (@id, @lot, @name, @number, @weight, @used, @qty, @inp, @err,
                     CASE WHEN @inp IS NOT NULL THEN 100 WHEN @err IS NOT NULL THEN 200 ELSE 0 END,
                     3, @own, @position)
            END
            """;
        cmd.Parameters.Add("@id", SqlDbType.UniqueIdentifier).Value = packet.PacketGuid;
        cmd.Parameters.Add("@lot", SqlDbType.UniqueIdentifier).Value = lotGuid;
        cmd.Parameters.Add("@name", SqlDbType.NVarChar).Value =
            string.IsNullOrWhiteSpace(packet.Name) ? packet.PacketGuid.ToString("D") : packet.Name;
        var number = cmd.Parameters.Add("@number", SqlDbType.Int);
        number.Value = TryNumber(packet.Number, out var parsed)
            ? parsed
            : DBNull.Value;
        cmd.Parameters.Add("@weight", SqlDbType.Decimal).Value = packet.WeightCt;
        cmd.Parameters.Add("@used", SqlDbType.Decimal).Value = packet.UsedWeightCt;
        cmd.Parameters.Add("@qty", SqlDbType.SmallInt).Value = checked((short)packet.Quantity);
        cmd.Parameters.Add("@inp", SqlDbType.NVarChar).Value = (object?)packet.Inp ?? DBNull.Value;
        cmd.Parameters.Add("@err", SqlDbType.NVarChar).Value = (object?)packet.LastError ?? DBNull.Value;
        cmd.Parameters.Add("@own", SqlDbType.SmallInt).Value = packet.OwnershipId is { } owner
            ? checked((short)owner)
            : DBNull.Value;
        cmd.Parameters.Add("@position", SqlDbType.NVarChar).Value = packet.ClassCode ?? string.Empty;
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task ReadChunkAsync(
        SqlConnection connection,
        IReadOnlyList<int> chunk,
        Dictionary<string, string?> found,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        var names = new string[chunk.Count];
        for (var i = 0; i < chunk.Count; i++)
        {
            names[i] = "@n" + i.ToString(CultureInfo.InvariantCulture);
            cmd.Parameters.Add(names[i], SqlDbType.Int).Value = chunk[i];
        }

        cmd.CommandText = $"""
            SELECT Number, LTRIM(RTRIM(DmdkCode))
            FROM {Table}
            WHERE Number IN ({string.Join(", ", names)})
            """;
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            if (reader.IsDBNull(0))
            {
                continue;
            }

            var number = Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture);
            var code = reader.IsDBNull(1) ? null : reader.GetString(1);
            found[NumberKey(number)] = string.IsNullOrWhiteSpace(code) ? null : code;
        }
    }

    private static bool TryNumber(string? text, out int number) =>
        int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out number);

    private static string NumberKey(int number) => number.ToString(CultureInfo.InvariantCulture);
}

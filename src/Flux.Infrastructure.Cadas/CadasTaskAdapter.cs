using System.Globalization;
using Flux.Application;
using Flux.Application.LotLoad;
using Flux.Application.Ports;
using Flux.Domain;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Flux.Infrastructure.Cadas;

/// <summary>
/// SQL к CADAS. Имена таблиц живут только здесь.
/// </summary>
public sealed class CadasTaskAdapter : ITaskSource, IParentDirectory, IResultSink
{
    private readonly CadasOptions _options;
    private readonly ILogger<CadasTaskAdapter> _logger;
    private readonly string _connectionString;

    /// <summary>Создаёт адаптер с строкой ConnectionStrings:CadasDb.</summary>
    public CadasTaskAdapter(
        IOptions<CadasOptions> options,
        ILogger<CadasTaskAdapter> logger,
        IConfiguration configuration)
    {
        _options = options.Value;
        _logger = logger;
        _connectionString = configuration.GetConnectionString("CadasDb")
            ?? throw new InvalidOperationException("ConnectionStrings:CadasDb не задан.");
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ReadyTask>> GetReadyTasksAsync(
        string goalType,
        CancellationToken cancellationToken = default)
    {
        if (!string.Equals(goalType, GoalTypes.LotLoad, StringComparison.Ordinal))
        {
            return [];
        }

        var tasks = new List<(Guid TaskGuid, Guid LotGuid)>();
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = """
                SELECT TaskGUID, MainItemGUID
                FROM Tasks
                WHERE TaskStateID = @state AND TaskTypeID = @type AND IsInError = 0
                """;
            cmd.Parameters.AddWithValue("@state", _options.ReadyTaskStateId);
            cmd.Parameters.AddWithValue("@type", _options.DiamondLotTaskTypeId);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                tasks.Add((reader.GetGuid(0), reader.GetGuid(1)));
            }
        }

        var ready = new List<ReadyTask>();
        foreach (var (taskGuid, lotGuid) in tasks)
        {
            var snapshot = await LoadSnapshotAsync(connection, taskGuid, lotGuid, cancellationToken);
            ready.Add(new ReadyTask(
                GoalTypes.LotLoad,
                SourceSystems.Cadas,
                taskGuid.ToString("D"),
                lotGuid.ToString("D"),
                snapshot.ToJson()));
        }

        return ready;
    }

    /// <inheritdoc />
    public async Task ClaimAsync(string externalId, CancellationToken cancellationToken = default)
    {
        if (_options.ClaimTaskStateId <= 0)
        {
            return;
        }

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE Tasks
            SET TaskStateID = @claim
            WHERE TaskGUID = @id AND TaskStateID = @ready AND IsInError = 0
            """;
        cmd.Parameters.AddWithValue("@claim", _options.ClaimTaskStateId);
        cmd.Parameters.AddWithValue("@ready", _options.ReadyTaskStateId);
        cmd.Parameters.AddWithValue("@id", Guid.Parse(externalId));
        var n = await cmd.ExecuteNonQueryAsync(cancellationToken);
        if (n == 0)
        {
            _logger.LogWarning("CADAS Claim: Tasks {Task} не обновлён (нет 1010).", externalId);
        }
    }

    /// <inheritdoc />
    public async Task<string?> FindParentInpAsync(
        string boxNumber,
        string boxDate,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        return await FindParentInpAsync(connection, boxNumber, boxDate, cancellationToken);
    }

    /// <inheritdoc />
    public async Task PublishAsync(GoalPublishRequest request, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(request.GoalType, GoalTypes.LotLoad, StringComparison.Ordinal))
        {
            return;
        }

        var snapshot = LotLoadSnapshot.Parse(request.SnapshotJson);
        if (!Guid.TryParse(snapshot.LotGuid, out var lotGuid)
            || !Guid.TryParse(snapshot.TaskGuid, out var taskGuid))
        {
            throw new InvalidOperationException("Снимок LotLoad без lotGuid/taskGuid.");
        }

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await UpsertDiamondLotAsync(connection, snapshot, lotGuid, cancellationToken);
        foreach (var packet in snapshot.Packets)
        {
            await UpsertDiamondPacketAsync(connection, lotGuid, packet, cancellationToken);
        }

        await using var cmd = connection.CreateCommand();
        if (request.Success)
        {
            cmd.CommandText = """
                UPDATE Tasks
                SET TaskStateID = @finished, IsInError = 0, LastError = NULL
                WHERE TaskGUID = @id
                """;
            cmd.Parameters.AddWithValue("@finished", _options.FinishedTaskStateId);
            cmd.Parameters.AddWithValue("@id", taskGuid);
        }
        else
        {
            cmd.CommandText = """
                UPDATE Tasks
                SET IsInError = 1, LastError = @err
                WHERE TaskGUID = @id
                """;
            cmd.Parameters.AddWithValue("@err", (object?)request.Error ?? "LotLoad failed");
            cmd.Parameters.AddWithValue("@id", taskGuid);
        }

        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<LotLoadSnapshot> LoadSnapshotAsync(
        SqlConnection connection,
        Guid taskGuid,
        Guid lotGuid,
        CancellationToken cancellationToken)
    {
        var snapshot = new LotLoadSnapshot
        {
            TaskGuid = taskGuid.ToString("D"),
            LotGuid = lotGuid.ToString("D"),
        };

        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = """
                SELECT OriginalPackageGUID, LegacyPackageNumber, LegacyPackageDate
                FROM CadasDiamondLots
                WHERE DiamondLotGUID = @lot
                """;
            cmd.Parameters.AddWithValue("@lot", lotGuid);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                var origin = reader.IsDBNull(0) ? (Guid?)null : reader.GetGuid(0);
                var legacyNumber = reader.IsDBNull(1) ? (int?)null : Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture);
                var legacyDate = reader.IsDBNull(2) ? (DateTime?)null : reader.GetDateTime(2);
                await reader.CloseAsync();
                if (origin is { } originGuid)
                {
                    var box = await LoadOriginBoxAsync(connection, originGuid, cancellationToken);
                    snapshot.BoxNumber = box.Number;
                    snapshot.BoxDate = box.Date;
                }
                else if (legacyNumber is > 0 && legacyDate is { } d)
                {
                    snapshot.BoxNumber = legacyNumber.Value.ToString(CultureInfo.InvariantCulture);
                    snapshot.BoxDate = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(snapshot.BoxNumber) && !string.IsNullOrWhiteSpace(snapshot.BoxDate))
        {
            snapshot.ParentInp = await FindParentInpAsync(
                connection,
                snapshot.BoxNumber,
                snapshot.BoxDate,
                cancellationToken);
        }

        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = """
                SELECT Weight, RoughDiamondWeight, DiamondName, CurrentPacketNumber,
                       QuantityOfDiamonds, DiamondState, DmdkCode
                FROM CadasDiamonds
                WHERE DiamondLotGUID = @lot
                """;
            cmd.Parameters.AddWithValue("@lot", lotGuid);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var state = reader.IsDBNull(5) ? 0 : Convert.ToInt32(reader.GetValue(5), CultureInfo.InvariantCulture);
                if (state == 100)
                {
                    continue;
                }

                var weight = reader.IsDBNull(0) ? 0m : reader.GetDecimal(0);
                var used = reader.IsDBNull(1) ? 0m : reader.GetDecimal(1);
                if (weight > used)
                {
                    used = weight;
                }

                snapshot.Packets.Add(new LotLoadPacketSnapshot
                {
                    PacketGuid = Guid.NewGuid(),
                    Name = reader.IsDBNull(2) ? null : reader.GetString(2),
                    Number = reader.IsDBNull(3) ? null : Convert.ToString(reader.GetValue(3), CultureInfo.InvariantCulture),
                    WeightCt = weight,
                    UsedWeightCt = used,
                    Quantity = reader.IsDBNull(4) ? 1 : Convert.ToInt32(reader.GetValue(4), CultureInfo.InvariantCulture),
                    Inp = reader.IsDBNull(6) ? null : reader.GetString(6),
                });
            }
        }

        return snapshot;
    }

    private static async Task<(string? Number, string? Date)> LoadOriginBoxAsync(
        SqlConnection connection,
        Guid originPackageGuid,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT Number, DateCreate
            FROM CadasResultPackages
            WHERE ResultPackageGUID = @id
            """;
        cmd.Parameters.AddWithValue("@id", originPackageGuid);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return (null, null);
        }

        var number = reader.IsDBNull(0) ? null : Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture);
        var date = reader.IsDBNull(1) ? (DateTime?)null : reader.GetDateTime(1);
        return (number, date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    private static async Task<string?> FindParentInpAsync(
        SqlConnection connection,
        string boxNumber,
        string boxDate,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT TOP 1 DmdkCode
            FROM Boxes4BA
            WHERE BoxNumber = @num
              AND CONVERT(date, BoxDate) = CONVERT(date, @dt)
              AND DmdkCode IS NOT NULL
              AND LTRIM(RTRIM(DmdkCode)) <> ''
            ORDER BY DmdkCode DESC
            """;
        cmd.Parameters.AddWithValue("@num", boxNumber);
        cmd.Parameters.AddWithValue("@dt", boxDate);
        var value = await cmd.ExecuteScalarAsync(cancellationToken);
        return value is string s && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;
    }

    private static async Task UpsertDiamondLotAsync(
        SqlConnection connection,
        LotLoadSnapshot snapshot,
        Guid lotGuid,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            IF EXISTS (SELECT 1 FROM DiamondLots WHERE DiamondLotGUID = @id OR DiamondLotUUID = @id)
            BEGIN
                UPDATE DiamondLots
                SET DmdkCode = COALESCE(@inp, DmdkCode),
                    BoxNumber = COALESCE(@box, BoxNumber),
                    BoxDate = COALESCE(@boxDate, BoxDate)
                WHERE DiamondLotGUID = @id OR DiamondLotUUID = @id
            END
            ELSE
            BEGIN
                INSERT INTO DiamondLots (DiamondLotGUID, BoxNumber, BoxDate, DmdkCode)
                VALUES (@id, @box, @boxDate, @inp)
            END
            """;
        cmd.Parameters.AddWithValue("@id", lotGuid);
        cmd.Parameters.AddWithValue("@inp", (object?)snapshot.ParentInp ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@box", (object?)snapshot.BoxNumber ?? DBNull.Value);
        cmd.Parameters.AddWithValue(
            "@boxDate",
            DateTime.TryParse(snapshot.BoxDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var bd)
                ? bd
                : DBNull.Value);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task UpsertDiamondPacketAsync(
        SqlConnection connection,
        Guid lotGuid,
        LotLoadPacketSnapshot packet,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            IF EXISTS (SELECT 1 FROM DiamondPackets WHERE DiamondPacketGUID = @id)
            BEGIN
                UPDATE DiamondPackets
                SET DmdkCode = COALESCE(@inp, DmdkCode),
                    Weight = @weight,
                    UsedWeight = @used,
                    DmdkSyncState = CASE WHEN @inp IS NULL THEN DmdkSyncState ELSE 100 END
                WHERE DiamondPacketGUID = @id
            END
            ELSE
            BEGIN
                INSERT INTO DiamondPackets
                    (DiamondPacketGUID, DiamondLotGUID, Name, Number, Weight, UsedWeight, Qty, DmdkCode, DmdkSyncState, GoodTypeID)
                VALUES
                    (@id, @lot, @name, @number, @weight, @used, @qty, @inp, CASE WHEN @inp IS NULL THEN 0 ELSE 100 END, 3)
            END
            """;
        cmd.Parameters.AddWithValue("@id", packet.PacketGuid);
        cmd.Parameters.AddWithValue("@lot", lotGuid);
        cmd.Parameters.AddWithValue("@name", (object?)packet.Name ?? (object)packet.PacketGuid.ToString("D"));
        cmd.Parameters.AddWithValue("@number", (object?)packet.Number ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@weight", packet.WeightCt);
        cmd.Parameters.AddWithValue("@used", packet.UsedWeightCt);
        cmd.Parameters.AddWithValue("@qty", packet.Quantity);
        cmd.Parameters.AddWithValue("@inp", (object?)packet.Inp ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }
}

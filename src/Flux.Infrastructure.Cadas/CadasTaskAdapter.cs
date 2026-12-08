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
public sealed class CadasTaskAdapter : ITaskSource, IParentDirectory, IResultSink, ILotOverlay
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

    /// <summary>Имя таблицы с учётом Cadas:Schema. Схема проверяется, в SQL не подставляется как значение.</summary>
    private string Table(string name)
    {
        var schema = _options.Schema?.Trim();
        if (string.IsNullOrEmpty(schema))
        {
            return $"[{name}]";
        }

        if (schema.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
        {
            throw new InvalidOperationException("Cadas:Schema содержит недопустимые символы.");
        }

        return $"[{schema}].[{name}]";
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
            cmd.CommandText = $"""
                SELECT TaskGUID, MainItemGUID
                FROM {Table("Tasks")}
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
        cmd.CommandText = $"""
            UPDATE {Table("Tasks")}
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
            cmd.CommandText = $"""
                UPDATE {Table("Tasks")}
                SET TaskStateID = @finished, IsInError = 0, LastError = NULL
                WHERE TaskGUID = @id
                """;
            cmd.Parameters.AddWithValue("@finished", _options.FinishedTaskStateId);
            cmd.Parameters.AddWithValue("@id", taskGuid);
        }
        else
        {
            cmd.CommandText = $"""
                UPDATE {Table("Tasks")}
                SET IsInError = 1, LastError = @err
                WHERE TaskGUID = @id
                """;
            cmd.Parameters.AddWithValue("@err", (object?)request.Error ?? "LotLoad failed");
            cmd.Parameters.AddWithValue("@id", taskGuid);
        }

        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task WriteParentLotAsync(string snapshotJson, CancellationToken cancellationToken = default) =>
        WriteOverlayAsync(snapshotJson, packets: false, cancellationToken);

    /// <inheritdoc />
    public Task WritePacketsAsync(string snapshotJson, CancellationToken cancellationToken = default) =>
        WriteOverlayAsync(snapshotJson, packets: true, cancellationToken);

    private async Task WriteOverlayAsync(string snapshotJson, bool packets, CancellationToken cancellationToken)
    {
        var snapshot = LotLoadSnapshot.Parse(snapshotJson);
        if (!Guid.TryParse(snapshot.LotGuid, out var lotGuid))
        {
            return;
        }

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await UpsertDiamondLotAsync(connection, snapshot, lotGuid, cancellationToken);
        if (!packets)
        {
            return;
        }

        foreach (var packet in snapshot.Packets)
        {
            await UpsertDiamondPacketAsync(connection, lotGuid, packet, cancellationToken);
        }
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
            cmd.CommandText = $"""
                SELECT OriginalPackageGUID, LegacyPackageNumber, LegacyPackageDate,
                       SubLotNumber, WeightForProduction, OwnershipID
                FROM {Table("CadasDiamondLots")}
                WHERE DiamondLotGUID = @lot
                """;
            cmd.Parameters.AddWithValue("@lot", lotGuid);
            await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                var origin = reader.IsDBNull(0) ? (Guid?)null : reader.GetGuid(0);
                var legacyNumber = reader.IsDBNull(1) ? (int?)null : Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture);
                var legacyDate = reader.IsDBNull(2) ? (DateTime?)null : reader.GetDateTime(2);
                snapshot.SubLotNumber = reader.IsDBNull(3)
                    ? null
                    : Convert.ToString(reader.GetValue(3), CultureInfo.InvariantCulture);
                snapshot.WeightForProduction = reader.IsDBNull(4)
                    ? null
                    : Convert.ToDecimal(reader.GetValue(4), CultureInfo.InvariantCulture);
                snapshot.OwnershipId = reader.IsDBNull(5)
                    ? null
                    : Convert.ToInt32(reader.GetValue(5), CultureInfo.InvariantCulture);
                snapshot.OriginPackageGuid = origin?.ToString("D");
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
            cmd.CommandText = $"""
                SELECT Weight, RoughDiamondWeight, DiamondName, CurrentPacketNumber,
                       QuantityOfDiamonds, DiamondState, DmdkCode, GohranPositionCode, OwnershipID
                FROM {Table("CadasDiamonds")}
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

                var weight = reader.IsDBNull(0) ? 0m : Convert.ToDecimal(reader.GetValue(0), CultureInfo.InvariantCulture);
                var used = reader.IsDBNull(1) ? 0m : Convert.ToDecimal(reader.GetValue(1), CultureInfo.InvariantCulture);
                if (weight > used)
                {
                    used = weight;
                }

                var position = reader.IsDBNull(7)
                    ? null
                    : Convert.ToString(reader.GetValue(7), CultureInfo.InvariantCulture)?.Trim();
                snapshot.Packets.Add(new LotLoadPacketSnapshot
                {
                    PacketGuid = Guid.NewGuid(),
                    Name = reader.IsDBNull(2) ? null : reader.GetString(2),
                    Number = reader.IsDBNull(3) ? null : Convert.ToString(reader.GetValue(3), CultureInfo.InvariantCulture),
                    WeightCt = weight,
                    UsedWeightCt = used,
                    Quantity = reader.IsDBNull(4) ? 1 : Convert.ToInt32(reader.GetValue(4), CultureInfo.InvariantCulture),
                    Inp = reader.IsDBNull(6) ? null : reader.GetString(6),
                    ClassCode = string.IsNullOrWhiteSpace(position) ? null : "91" + position,
                    OwnershipId = reader.IsDBNull(8)
                        ? snapshot.OwnershipId
                        : Convert.ToInt32(reader.GetValue(8), CultureInfo.InvariantCulture),
                });
            }
        }

        if (snapshot.Packets.Count == 0)
        {
            _logger.LogWarning("CADAS: лот {Lot} без камней для LoadLot.", lotGuid);
        }

        return snapshot;
    }

    private async Task<(string? Number, string? Date)> LoadOriginBoxAsync(
        SqlConnection connection,
        Guid originPackageGuid,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = $"""
            SELECT Number, DateCreate
            FROM {Table("CadasResultPackages")}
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

    private async Task<string?> FindParentInpAsync(
        SqlConnection connection,
        string boxNumber,
        string boxDate,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = $"""
            SELECT TOP 1 DmdkCode
            FROM {Table("Boxes4BA")}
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

    private async Task UpsertDiamondLotAsync(
        SqlConnection connection,
        LotLoadSnapshot snapshot,
        Guid lotGuid,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        var lots = Table("DiamondLots");
        cmd.CommandText = $"""
            IF EXISTS (SELECT 1 FROM {lots} WHERE DiamondLotGUID = @id OR DiamondLotUUID = @id)
            BEGIN
                UPDATE {lots}
                SET DmdkCode = COALESCE(@inp, DmdkCode),
                    BoxNumber = COALESCE(@box, BoxNumber),
                    BoxDate = COALESCE(@boxDate, BoxDate)
                WHERE DiamondLotGUID = @id OR DiamondLotUUID = @id
            END
            ELSE
            BEGIN
                INSERT INTO {lots}
                    (DiamondLotGUID, ParentTaskGUID, OriginPackageGUID, BoxNumber, BoxDate, DmdkCode,
                     SubLotNumber, WeightForProduction, OwnershipID)
                VALUES
                    (@id, @task, @origin, @box, @boxDate, @inp, @sublot, @wfp, @own)
            END
            """;
        cmd.Parameters.AddWithValue("@id", lotGuid);
        cmd.Parameters.AddWithValue("@inp", (object?)snapshot.ParentInp ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@task", Guid.TryParse(snapshot.TaskGuid, out var taskGuid) ? taskGuid : DBNull.Value);
        cmd.Parameters.AddWithValue(
            "@origin",
            Guid.TryParse(snapshot.OriginPackageGuid, out var originGuid) ? originGuid : DBNull.Value);
        cmd.Parameters.AddWithValue("@sublot", (object?)snapshot.SubLotNumber ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@wfp", (object?)snapshot.WeightForProduction ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@own", (object?)snapshot.OwnershipId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@box", (object?)snapshot.BoxNumber ?? DBNull.Value);
        cmd.Parameters.AddWithValue(
            "@boxDate",
            DateTime.TryParse(snapshot.BoxDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var bd)
                ? bd
                : DBNull.Value);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task UpsertDiamondPacketAsync(
        SqlConnection connection,
        Guid lotGuid,
        LotLoadPacketSnapshot packet,
        CancellationToken cancellationToken)
    {
        await using var cmd = connection.CreateCommand();
        var packets = Table("DiamondPackets");
        cmd.CommandText = $"""
            IF EXISTS (SELECT 1 FROM {packets} WHERE DiamondPacketGUID = @id)
            BEGIN
                UPDATE {packets}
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
                INSERT INTO {packets}
                    (DiamondPacketGUID, DiamondLotGUID, Name, Number, Weight, UsedWeight, Qty,
                     DmdkCode, DmdkLastError, DmdkSyncState, GoodTypeID, OwnershipID, PositionCode)
                VALUES
                    (@id, @lot, @name, @number, @weight, @used, @qty, @inp, @err,
                     CASE WHEN @inp IS NOT NULL THEN 100 WHEN @err IS NOT NULL THEN 200 ELSE 0 END,
                     3, @own, @position)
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
        cmd.Parameters.AddWithValue("@err", (object?)packet.LastError ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@own", (object?)packet.OwnershipId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@position", (object?)packet.ClassCode ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }
}

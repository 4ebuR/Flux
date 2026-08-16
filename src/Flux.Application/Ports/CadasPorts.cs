namespace Flux.Application.Ports;

/// <summary>
/// Read-only доступ к данным CADAS для формирования входящих бизнес-целей.
/// </summary>
public interface ICadasLotSource
{
    /// <summary>
    /// Возвращает лоты, готовые к выгрузке в GIIS (аналог Task state 1010).
    /// </summary>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список кандидатов на создание цели LotLoad.</returns>
    Task<IReadOnlyList<CadasLotCandidate>> GetReadyLotsAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Запись результатов интеграции обратно в CADAS (write-back).
/// </summary>
public interface ICadasResultSink
{
    /// <summary>
    /// Публикует финальный результат загрузки лота: ИНП по пакетам и статус задачи.
    /// </summary>
    /// <param name="result">Итог выполнения BusinessGoal LotLoad.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    Task PublishLotLoadResultAsync(LotLoadResult result, CancellationToken cancellationToken = default);
}

/// <summary>
/// Лот CADAS, готовый к созданию бизнес-цели Flux.
/// </summary>
/// <param name="LotGuid">Идентификатор лота в CADAS (MainItemGUID).</param>
/// <param name="TaskGuid">Идентификатор задачи CADAS.</param>
/// <param name="ParentInp">ИНП родительской партии в GIIS (DmdkCode), если известен.</param>
public sealed record CadasLotCandidate(
    Guid LotGuid,
    Guid TaskGuid,
    string? ParentInp);

/// <summary>
/// Результат регистрации одного пакета (позиции) лота в GIIS.
/// </summary>
/// <param name="PacketGuid">Стабильный идентификатор пакета (используется как index в SendBatch).</param>
/// <param name="Inp">Присвоенный GIIS ИНП при успехе.</param>
/// <param name="Error">Текст ошибки при неуспехе.</param>
public sealed record LotLoadPacketResult(Guid PacketGuid, string? Inp, string? Error);

/// <summary>
/// Финальный результат бизнес-цели загрузки лота для write-back в CADAS.
/// </summary>
/// <param name="LotGuid">Идентификатор лота в CADAS.</param>
/// <param name="TaskGuid">Идентификатор задачи CADAS.</param>
/// <param name="BusinessGoalId">Идентификатор цели во Flux.</param>
/// <param name="Success">Признак успешного завершения всех пакетов.</param>
/// <param name="Packets">Результаты по каждому пакету.</param>
/// <param name="Error">Общая ошибка цели, если Success = false.</param>
public sealed record LotLoadResult(
    Guid LotGuid,
    Guid TaskGuid,
    Guid BusinessGoalId,
    bool Success,
    IReadOnlyList<LotLoadPacketResult> Packets,
    string? Error);

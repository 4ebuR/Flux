using Flux.Domain.Entities;

namespace Flux.Application.Ports;

/// <summary>
/// Кандидат от поставщика задач. Имена таблиц CADAS сюда не входят.
/// </summary>
/// <param name="GoalType">Тип цели, сейчас LotLoad.</param>
/// <param name="SourceSystem">Поставщик, например CADAS.</param>
/// <param name="ExternalId">Идемпотентный id задачи у поставщика (TaskGuid).</param>
/// <param name="SourceDocument">Документ поставщика (LotGuid).</param>
/// <param name="SnapshotJson">Снимок входа (TargetParamsJson).</param>
public sealed record ReadyTask(
    string GoalType,
    string SourceSystem,
    string ExternalId,
    string SourceDocument,
    string SnapshotJson);

/// <summary>
/// Чтение готовых задач у поставщика.
/// </summary>
public interface ITaskSource
{
    /// <summary>Задачи указанного типа, которые ещё можно захватить.</summary>
    Task<IReadOnlyList<ReadyTask>> GetReadyTasksAsync(
        string goalType,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Помечает задачу взятой во Flux (для CADAS: 1010 → 1015). Не меняет схему поставщика.
    /// </summary>
    Task ClaimAsync(string externalId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Справочник родителя (для LotLoad — ИНП ведомости по номеру/дате бокса).
/// </summary>
public interface IParentDirectory
{
    /// <summary>ИНП родителя или null, если ведомость ещё не загружена.</summary>
    Task<string?> FindParentInpAsync(
        string boxNumber,
        string boxDate,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Write-back результата цели поставщику.
/// </summary>
public interface IResultSink
{
    /// <summary>Пишет overlay и финальный статус задачи. Идемпотентно.</summary>
    Task PublishAsync(GoalPublishRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// Запрос write-back. Поля снимка — JSON, без имён таблиц CADAS.
/// </summary>
/// <param name="GoalType">Тип цели.</param>
/// <param name="Success">Цель Completed.</param>
/// <param name="Error">Текст ошибки, если не успех.</param>
/// <param name="SnapshotJson">Снимок с packetGuid и inp, если уже есть.</param>
public sealed record GoalPublishRequest(
    string GoalType,
    bool Success,
    string? Error,
    string SnapshotJson);

/// <summary>
/// Уведомление людей (письмо алмазам и т.п.). Не SMTP внутри Planner.
/// </summary>
public interface INotificationSink
{
    /// <summary>Отправляет событие. Повтор с тем же DedupeKey — no-op, если реализация хранит ключ.</summary>
    Task NotifyAsync(NotificationRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// Событие уведомления.
/// </summary>
/// <param name="Kind">Тип, например parent-missing.</param>
/// <param name="DedupeKey">Один раз на бокс: LotLoad|parent-missing|{boxNumber}|{boxDate}.</param>
/// <param name="Subject">Тема.</param>
/// <param name="Body">Текст.</param>
public sealed record NotificationRequest(
    string Kind,
    string DedupeKey,
    string Subject,
    string Body);

/// <summary>
/// Overlay учёта у поставщика до финального Finished (лот и пакеты).
/// </summary>
public interface ILotOverlay
{
    /// <summary>Строка лота с родительским ИНП.</summary>
    Task WriteParentLotAsync(string snapshotJson, CancellationToken cancellationToken = default);

    /// <summary>Пакеты до SendBatch (index = packetGuid).</summary>
    Task WritePacketsAsync(string snapshotJson, CancellationToken cancellationToken = default);
}

/// <summary>
/// Планировщик одной цели. Не вызывает SOAP.
/// </summary>
public interface IGoalPlanner
{
    /// <summary>Тип цели, например LotLoad.</summary>
    string GoalType { get; }

    /// <summary>Один тик: создать шаги, закрыть цель, скорректировать снимок.</summary>
    Task ProgressAsync(BusinessGoal goal, CancellationToken cancellationToken = default);
}

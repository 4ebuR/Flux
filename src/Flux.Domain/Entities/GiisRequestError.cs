using Flux.Domain.Enums;

namespace Flux.Domain.Entities;

/// <summary>
/// Сбой Send или Check. Успешный вызов сюда не пишется.
/// Строка остаётся после переноса giis_request в архив.
/// </summary>
public sealed class GiisRequestError
{
    /// <summary>Идентификатор строки.</summary>
    public Guid Id { get; set; }

    /// <summary>Кластерный порядковый ключ.</summary>
    public long SeqId { get; set; }

    /// <summary>Запрос, к которому относится сбой. Внешнего ключа нет.</summary>
    public Guid GiisRequestId { get; set; }

    /// <summary>Номер сбоя внутри запроса, с 1.</summary>
    public int AttemptNo { get; set; }

    /// <summary>Send или Check.</summary>
    public GiisRequestErrorKind Kind { get; set; }

    /// <summary>Когда сбой записан (UTC).</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Статус Flux в момент сбоя.</summary>
    public GiisRequestStatus Status { get; set; }

    /// <summary>Сырой статус ГИИС, если он уже был.</summary>
    public string? GiisStatus { get; set; }

    /// <summary>Код ошибки.</summary>
    public string? ErrorCode { get; set; }

    /// <summary>Текст для карточки.</summary>
    public string? Message { get; set; }

    /// <summary>messageId, если к этой попытке он уже был.</summary>
    public Guid? MessageId { get; set; }
}

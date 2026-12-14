using Flux.Domain.Enums;

namespace Flux.Domain;

/// <summary>
/// Какие giis_request можно убрать из горячей очереди Check.
/// </summary>
public static class GiisRequestArchivePolicy
{
    /// <summary>
    /// Терминальный транспорт: CheckWorker больше не смотрит на строку.
    /// New / SentToProxy / Processing остаются в операционной таблице.
    /// </summary>
    public static bool IsArchivable(GiisRequestStatus status) =>
        status is GiisRequestStatus.Success
            or GiisRequestStatus.PartialSuccess
            or GiisRequestStatus.Error
            or GiisRequestStatus.Stopped;
}

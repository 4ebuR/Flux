using Flux.Domain.Enums;

namespace Flux.Domain;

/// <summary>
/// Какие gis_request можно убрать из горячей очереди Check.
/// </summary>
public static class GisRequestArchivePolicy
{
    /// <summary>
    /// Терминальный транспорт: CheckWorker больше не смотрит на строку.
    /// New / SentToProxy / Processing остаются в операционной таблице.
    /// </summary>
    public static bool IsArchivable(GisRequestStatus status) =>
        status is GisRequestStatus.Success
            or GisRequestStatus.PartialSuccess
            or GisRequestStatus.Error
            or GisRequestStatus.Stopped;
}

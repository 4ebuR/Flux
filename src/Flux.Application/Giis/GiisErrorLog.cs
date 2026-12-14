using Flux.Application.Ports;
using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.Application.Giis;

/// <summary>
/// Сборка строки giis_request_error. Номер попытки назначает хранилище.
/// </summary>
public static class GiisErrorLog
{
    /// <summary>Текст Check: общая ошибка и сообщения failure[].</summary>
    public static string? DescribeCheck(GiisCheckResult check)
    {
        ArgumentNullException.ThrowIfNull(check);

        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(check.ErrorMessage))
        {
            parts.Add(check.ErrorMessage.Trim());
        }

        foreach (var failure in check.Failure)
        {
            if (!string.IsNullOrWhiteSpace(failure.Message))
            {
                parts.Add(failure.Message.Trim());
            }
        }

        return parts.Count == 0 ? null : string.Join("; ", parts.Distinct());
    }

    /// <summary>Строка сбоя. AttemptNo заполняет репозиторий.</summary>
    public static GiisRequestError Create(
        GiisRequest request,
        GiisRequestErrorKind kind,
        DateTimeOffset at,
        string? message,
        GiisRequestStatus? status = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new GiisRequestError
        {
            Id = Guid.NewGuid(),
            GiisRequestId = request.Id,
            Kind = kind,
            CreatedAt = at,
            Status = status ?? request.Status,
            GiisStatus = Cut(request.GiisStatus, 16),
            ErrorCode = Cut(request.ErrorCode, 64),
            Message = Cut(message, 1000),
            MessageId = request.MessageId,
        };
    }

    private static string? Cut(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();
        return text.Length <= max ? text : text[..max];
    }
}

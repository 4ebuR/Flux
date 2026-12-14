using Flux.Application.Ports;
using Flux.Domain.Entities;
using Flux.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Flux.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF-реализация <see cref="IGisRequestRepository"/>.
/// </summary>
public sealed class GisRequestRepository(FluxDbContext db) : IGisRequestRepository
{
    /// <inheritdoc />
    public async Task AddAsync(GisRequest request, CancellationToken cancellationToken = default)
    {
        db.GisRequests.Add(request);
        await Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<GisRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.GisRequests.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task<GisRequest?> GetByIdempotencyKeyAsync(
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        db.GisRequests.FirstOrDefaultAsync(x => x.IdempotencyKey == idempotencyKey, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<GisRequest>> ListReadyToSendAsync(
        int take,
        CancellationToken cancellationToken = default) =>
        await db.GisRequests
            .Where(x => x.Status == GisRequestStatus.New && x.MessageId == null)
            .OrderBy(x => x.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<GisRequest>> ListDueForCheckAsync(
        DateTimeOffset utcNow,
        int take,
        CancellationToken cancellationToken = default) =>
        await db.GisRequests
            .Where(x =>
                (x.Status == GisRequestStatus.SentToProxy || x.Status == GisRequestStatus.Processing)
                && x.NextCheckAt != null
                && x.NextCheckAt <= utcNow)
            .OrderBy(x => x.NextCheckAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task UpdateAsync(GisRequest request, CancellationToken cancellationToken = default)
    {
        db.GisRequests.Update(request);
        await Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<int> ArchiveTerminalAsync(int take, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
    {
        var due = await db.GisRequests
            .Where(x =>
                x.Status == GisRequestStatus.Success
                || x.Status == GisRequestStatus.PartialSuccess
                || x.Status == GisRequestStatus.Error
                || x.Status == GisRequestStatus.Stopped)
            .OrderBy(x => x.SeqId)
            .Take(take)
            .ToListAsync(cancellationToken);

        if (due.Count == 0)
        {
            return 0;
        }

        foreach (var request in due)
        {
            db.GisRequestArchives.Add(GisRequestArchive.From(request, utcNow));
            db.GisRequests.Remove(request);
        }

        return due.Count;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GisRequest>> ListRecentByMethodAsync(
        string methodName,
        int take,
        GisRequestStatus? status = null,
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        var (seq, messageId, text) = ParseSearch(search);
        var query = db.GisRequests.AsNoTracking().Where(x => x.MethodName == methodName);
        if (status is not null)
        {
            query = query.Where(x => x.Status == status);
        }

        if (text is not null)
        {
            query = query.Where(x =>
                x.SourceDocument.Contains(text)
                || (seq != null && x.SeqId == seq)
                || (messageId != null && x.MessageId == messageId));
        }

        return await query.OrderByDescending(x => x.CreatedAt).Take(take).ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GisRequestArchive>> ListRecentArchiveByMethodAsync(
        string methodName,
        int take,
        GisRequestStatus? status = null,
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        var (seq, messageId, text) = ParseSearch(search);
        var query = db.GisRequestArchives.AsNoTracking().Where(x => x.MethodName == methodName);
        if (status is not null)
        {
            query = query.Where(x => x.Status == status);
        }

        if (text is not null)
        {
            query = query.Where(x =>
                x.SourceDocument.Contains(text)
                || (seq != null && x.SeqId == seq)
                || (messageId != null && x.MessageId == messageId));
        }

        return await query.OrderByDescending(x => x.ArchivedAt).Take(take).ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<GisRequestStatus, int>> CountByMethodAsync(
        string methodName,
        CancellationToken cancellationToken = default)
    {
        var live = await db.GisRequests.AsNoTracking()
            .Where(x => x.MethodName == methodName)
            .GroupBy(x => x.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var archived = await db.GisRequestArchives.AsNoTracking()
            .Where(x => x.MethodName == methodName)
            .GroupBy(x => x.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var counts = new Dictionary<GisRequestStatus, int>();
        foreach (var row in live.Concat(archived))
        {
            counts[row.Status] = counts.GetValueOrDefault(row.Status) + row.Count;
        }

        return counts;
    }

    private static (long? Seq, Guid? MessageId, string? Text) ParseSearch(string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return (null, null, null);
        }

        var text = search.Trim();
        var seqText = text.StartsWith("REQ-", StringComparison.OrdinalIgnoreCase) ? text[4..] : text;
        long? seq = long.TryParse(seqText, out var parsedSeq) ? parsedSeq : null;
        Guid? messageId = Guid.TryParse(text, out var parsedId) ? parsedId : null;
        return (seq, messageId, text);
    }
}

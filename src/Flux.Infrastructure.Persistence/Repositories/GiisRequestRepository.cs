using Flux.Application.Ports;
using Flux.Domain.Entities;
using Flux.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Flux.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF-реализация <see cref="IGiisRequestRepository"/>.
/// </summary>
public sealed class GiisRequestRepository(FluxDbContext db) : IGiisRequestRepository
{
    /// <inheritdoc />
    public async Task AddAsync(GiisRequest request, CancellationToken cancellationToken = default)
    {
        db.GiisRequests.Add(request);
        await Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<GiisRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.GiisRequests.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task<GiisRequest?> GetByIdempotencyKeyAsync(
        string idempotencyKey,
        CancellationToken cancellationToken = default) =>
        db.GiisRequests.FirstOrDefaultAsync(x => x.IdempotencyKey == idempotencyKey, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<GiisRequest>> ListReadyToSendAsync(
        int take,
        CancellationToken cancellationToken = default) =>
        await db.GiisRequests
            .Where(x => x.Status == GiisRequestStatus.New && x.MessageId == null)
            .OrderBy(x => x.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<GiisRequest>> ListDueForCheckAsync(
        DateTimeOffset utcNow,
        int take,
        CancellationToken cancellationToken = default) =>
        await db.GiisRequests
            .Where(x =>
                (x.Status == GiisRequestStatus.SentToProxy || x.Status == GiisRequestStatus.Processing)
                && x.NextCheckAt != null
                && x.NextCheckAt <= utcNow)
            .OrderBy(x => x.NextCheckAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task UpdateAsync(GiisRequest request, CancellationToken cancellationToken = default)
    {
        db.GiisRequests.Update(request);
        await Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<int> ArchiveTerminalAsync(int take, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
    {
        var due = await db.GiisRequests
            .Where(x =>
                x.Status == GiisRequestStatus.Success
                || x.Status == GiisRequestStatus.PartialSuccess
                || x.Status == GiisRequestStatus.Error
                || x.Status == GiisRequestStatus.Stopped)
            .OrderBy(x => x.SeqId)
            .Take(take)
            .ToListAsync(cancellationToken);

        if (due.Count == 0)
        {
            return 0;
        }

        foreach (var request in due)
        {
            db.GiisRequestArchives.Add(GiisRequestArchive.From(request, utcNow));
            db.GiisRequests.Remove(request);
        }

        return due.Count;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GiisRequest>> ListRecentByMethodAsync(
        string? methodName,
        int take,
        GiisRequestStatus? status = null,
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        var (seq, messageId, text) = ParseSearch(search);
        var query = db.GiisRequests.AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(methodName))
        {
            query = query.Where(x => x.MethodName == methodName);
        }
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
    public async Task<IReadOnlyList<GiisRequestArchive>> ListRecentArchiveByMethodAsync(
        string? methodName,
        int take,
        GiisRequestStatus? status = null,
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        var (seq, messageId, text) = ParseSearch(search);
        var query = db.GiisRequestArchives.AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(methodName))
        {
            query = query.Where(x => x.MethodName == methodName);
        }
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
    public async Task<IReadOnlyDictionary<GiisRequestStatus, int>> CountByMethodAsync(
        string? methodName,
        CancellationToken cancellationToken = default)
    {
        var liveQuery = db.GiisRequests.AsNoTracking().AsQueryable();
        var archiveQuery = db.GiisRequestArchives.AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(methodName))
        {
            liveQuery = liveQuery.Where(x => x.MethodName == methodName);
            archiveQuery = archiveQuery.Where(x => x.MethodName == methodName);
        }

        var live = await liveQuery
            .GroupBy(x => x.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var archived = await archiveQuery
            .GroupBy(x => x.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var counts = new Dictionary<GiisRequestStatus, int>();
        foreach (var row in live.Concat(archived))
        {
            counts[row.Status] = counts.GetValueOrDefault(row.Status) + row.Count;
        }

        return counts;
    }

    /// <inheritdoc />
    public async Task AddErrorAsync(GiisRequestError error, CancellationToken cancellationToken = default)
    {
        var max = await db.GiisRequestErrors
            .Where(x => x.GiisRequestId == error.GiisRequestId)
            .Select(x => (int?)x.AttemptNo)
            .MaxAsync(cancellationToken);
        error.AttemptNo = (max ?? 0) + 1;
        db.GiisRequestErrors.Add(error);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GiisRequestError>> ListErrorsAsync(
        Guid gisRequestId,
        CancellationToken cancellationToken = default) =>
        await db.GiisRequestErrors.AsNoTracking()
            .Where(x => x.GiisRequestId == gisRequestId)
            .OrderBy(x => x.AttemptNo)
            .ToListAsync(cancellationToken);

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

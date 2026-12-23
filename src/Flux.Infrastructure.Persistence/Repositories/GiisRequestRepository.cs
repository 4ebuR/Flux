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
    public Task<GiisRequest?> GetBySeqIdAsync(long seqId, CancellationToken cancellationToken = default) =>
        db.GiisRequests.AsNoTracking().FirstOrDefaultAsync(x => x.SeqId == seqId, cancellationToken);

    /// <inheritdoc />
    public Task<GiisRequestArchive?> GetArchiveBySeqIdAsync(long seqId, CancellationToken cancellationToken = default) =>
        db.GiisRequestArchives.AsNoTracking().FirstOrDefaultAsync(x => x.SeqId == seqId, cancellationToken);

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
    public async Task<IReadOnlyList<GiisRequest>> ListForScreenAsync(
        GiisQueueFilter filter,
        CancellationToken cancellationToken = default)
    {
        if (!TryParseIdentity(filter.Search, out var seq, out var messageId) && !filter.MatchDocument)
        {
            return [];
        }

        var query = ApplyScreen(db.GiisRequests.AsNoTracking(), filter, seq, messageId);
        return await query.OrderByDescending(x => x.CreatedAt).Take(filter.Take).ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GiisRequestArchive>> ListArchiveForScreenAsync(
        GiisQueueFilter filter,
        CancellationToken cancellationToken = default)
    {
        if (!TryParseIdentity(filter.Search, out var seq, out var messageId) && !filter.MatchDocument)
        {
            return [];
        }

        var query = ApplyScreen(db.GiisRequestArchives.AsNoTracking(), filter, seq, messageId);
        return await query.OrderByDescending(x => x.CreatedAt).Take(filter.Take).ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> ListSourceDocumentsAsync(
        string fragment,
        int take,
        CancellationToken cancellationToken = default)
    {
        var text = fragment.Trim();
        if (text.Length == 0)
        {
            return [];
        }

        var live = db.GiisRequests.AsNoTracking()
            .Where(x => x.SourceDocument.Contains(text))
            .Select(x => x.SourceDocument);
        var archived = db.GiisRequestArchives.AsNoTracking()
            .Where(x => x.SourceDocument.Contains(text))
            .Select(x => x.SourceDocument);
        return await live.Union(archived).OrderBy(x => x).Take(take).ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<GiisRequestStatus, int>> CountByMethodAsync(
        string? methodName,
        bool? isManual = null,
        CancellationToken cancellationToken = default)
    {
        var liveQuery = db.GiisRequests.AsNoTracking().AsQueryable();
        var archiveQuery = db.GiisRequestArchives.AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(methodName))
        {
            liveQuery = liveQuery.Where(x => x.MethodName == methodName);
            archiveQuery = archiveQuery.Where(x => x.MethodName == methodName);
        }

        if (isManual is bool manual)
        {
            liveQuery = liveQuery.Where(x => x.IsManual == manual);
            archiveQuery = archiveQuery.Where(x => x.IsManual == manual);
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

    private static IQueryable<T> ApplyScreen<T>(
        IQueryable<T> query,
        GiisQueueFilter filter,
        long? seq,
        Guid? messageId)
        where T : class
    {
        if (!string.IsNullOrEmpty(filter.MethodName))
        {
            var methodName = filter.MethodName;
            query = query.Where(x => EF.Property<string>(x, nameof(GiisRequest.MethodName)) == methodName);
        }

        if (filter.Status is { } status)
        {
            query = query.Where(x => EF.Property<GiisRequestStatus>(x, nameof(GiisRequest.Status)) == status);
        }

        if (filter.IsManual is bool manual)
        {
            query = query.Where(x => EF.Property<bool>(x, nameof(GiisRequest.IsManual)) == manual);
        }

        if (seq is long seqValue)
        {
            query = query.Where(x => EF.Property<long>(x, nameof(GiisRequest.SeqId)) == seqValue);
        }
        else if (messageId is Guid messageValue)
        {
            if (filter.MatchDocument && !string.IsNullOrWhiteSpace(filter.Search))
            {
                var text = filter.Search.Trim();
                query = query.Where(x =>
                    EF.Property<Guid?>(x, nameof(GiisRequest.MessageId)) == messageValue
                    || EF.Property<string>(x, nameof(GiisRequest.SourceDocument)).Contains(text));
            }
            else
            {
                query = query.Where(x => EF.Property<Guid?>(x, nameof(GiisRequest.MessageId)) == messageValue);
            }
        }
        else if (filter.MatchDocument && !string.IsNullOrWhiteSpace(filter.Search))
        {
            var text = filter.Search.Trim();
            query = query.Where(x => EF.Property<string>(x, nameof(GiisRequest.SourceDocument)).Contains(text));
        }

        var keys = filter.Keys.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToArray();
        if (keys.Length > 0)
        {
            query = query.Where(x => keys.Contains(EF.Property<string>(x, nameof(GiisRequest.SourceDocument))));
        }

        if (!string.IsNullOrEmpty(filter.RequestIdPrefix))
        {
            var prefix = filter.RequestIdPrefix;
            query = query.Where(x => EF.Property<string>(x, nameof(GiisRequest.RequestId)).StartsWith(prefix));
        }

        if (filter.CreatedFrom is { } createdFrom)
        {
            query = query.Where(x => EF.Property<DateTimeOffset>(x, nameof(GiisRequest.CreatedAt)) >= createdFrom);
        }

        if (filter.CreatedTo is { } createdTo)
        {
            query = query.Where(x => EF.Property<DateTimeOffset>(x, nameof(GiisRequest.CreatedAt)) < createdTo);
        }

        return query;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GiisStepRequest>> ListByPlanStepIdsAsync(
        IReadOnlyCollection<Guid> planStepIds,
        CancellationToken cancellationToken = default)
    {
        if (planStepIds.Count == 0)
        {
            return [];
        }

        var live = await db.GiisRequests
            .AsNoTracking()
            .Where(x => x.PlanStepId != null && planStepIds.Contains(x.PlanStepId.Value))
            .Select(x => new GiisStepRequest(
                x.Id,
                x.SeqId,
                x.PlanStepId!.Value,
                x.Status,
                x.MessageId,
                x.ErrorCode,
                x.ErrorInfoJson,
                x.CreatedAt,
                x.UpdatedAt))
            .ToListAsync(cancellationToken);
        var archived = await db.GiisRequestArchives
            .AsNoTracking()
            .Where(x => x.PlanStepId != null && planStepIds.Contains(x.PlanStepId.Value))
            .Select(x => new GiisStepRequest(
                x.Id,
                x.SeqId,
                x.PlanStepId!.Value,
                x.Status,
                x.MessageId,
                x.ErrorCode,
                x.ErrorInfoJson,
                x.CreatedAt,
                x.UpdatedAt))
            .ToListAsync(cancellationToken);
        return live.Concat(archived).ToList();
    }

    /// <summary>Пустой поиск подходит. Непустой текст без номера и messageId не подходит ни одной строке.</summary>
    private static bool TryParseIdentity(string? search, out long? seq, out Guid? messageId)
    {
        seq = null;
        messageId = null;
        if (string.IsNullOrWhiteSpace(search))
        {
            return true;
        }

        var text = search.Trim();
        var seqText = text.StartsWith("REQ-", StringComparison.OrdinalIgnoreCase) ? text[4..] : text;
        if (long.TryParse(seqText, out var parsedSeq))
        {
            seq = parsedSeq;
        }

        if (Guid.TryParse(text, out var parsedId))
        {
            messageId = parsedId;
        }

        return seq is not null || messageId is not null;
    }
}

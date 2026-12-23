using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.Application.LotLoad;

/// <summary>Статус этапа на экране задач.</summary>
public enum TaskStageStatus
{
    /// <summary>Этап ещё не начат.</summary>
    Waiting = 0,

    /// <summary>Этап идёт.</summary>
    Running = 1,

    /// <summary>Этап закончен.</summary>
    Done = 2,

    /// <summary>Этап закончен с ошибкой.</summary>
    Error = 3,

    /// <summary>Этап этой задаче не понадобился.</summary>
    Skipped = 4,
}

/// <summary>Одна строка этапа на экране задач.</summary>
public sealed record TaskStageRow(
    string Name,
    string Result,
    TaskStageStatus Status,
    DateTimeOffset? StartedAt,
    DateTimeOffset? UpdatedAt,
    string? Error,
    long? RequestSeqId);

/// <summary>Этапы LotLoad для экрана задач. Сайт CADAS не читает.</summary>
public static class LotLoadTaskStages
{
    /// <summary>Собирает этапы по цели, снимку, шагам и запросам.</summary>
    public static IReadOnlyList<TaskStageRow> Build(
        BusinessGoal goal,
        LotLoadSnapshot snapshot,
        IReadOnlyList<PlanStep> steps,
        IReadOnlyDictionary<Guid, GiisStepRequest> requests)
    {
        var get = steps.FirstOrDefault(x => x.MethodName == GiisMethodPair.SendGetBatch);
        var sends = steps.Where(x => x.MethodName == GiisMethodPair.SendBatch).ToList();
        var lookups = steps.Where(x => x.MethodName == GiisMethodPair.SendGetBatchHierarchy).ToList();
        var getRequest = RequestOf(get, requests);
        var sendRequests = sends.Select(x => RequestOf(x, requests)).Where(x => x is not null).Cast<GiisStepRequest>().ToList();
        var lookupRequests = lookups.Select(x => RequestOf(x, requests)).Where(x => x is not null).Cast<GiisStepRequest>().ToList();
        var failed = goal.Status == BusinessGoalStatus.Failed;
        var stopped = goal.Status == BusinessGoalStatus.Stopped;
        var completed = goal.Status == BusinessGoalStatus.Completed;
        var massError = failed && Contains(snapshot.LastError, "масс");
        var getError = failed && Contains(snapshot.LastError, "SendGetBatch");
        var lookupError = failed && Contains(snapshot.LastError, "детей");
        var missingPackets = LotLoadPacketFacts.MissingPacketsError(snapshot) is not null
            || Contains(snapshot.LastError, "Пакеты не найдены");

        return ApplyTickFailure(
            goal,
            snapshot,
            [
                Claim(goal, snapshot),
                Parent(goal, snapshot, get),
                LotOverlay(goal, snapshot, get, failed, stopped, missingPackets),
                GetBatch(goal, snapshot, get, getRequest, getError, snapshot.LastError, missingPackets, failed, stopped),
                Mass(goal, snapshot, get, massError, failed, stopped, missingPackets),
                Packets(goal, snapshot, get, sends, failed, stopped, missingPackets),
                Send(goal, snapshot, sends, sendRequests, failed, stopped, completed, missingPackets),
                CheckSend(goal, snapshot, sends, sendRequests, failed, stopped, completed, missingPackets),
                Lookup(goal, snapshot, sends, lookups, lookupRequests, lookupError, completed, failed, stopped, missingPackets),
                Close(goal, snapshot),
            ]);
    }

    private static IReadOnlyList<TaskStageRow> ApplyTickFailure(
        BusinessGoal goal,
        LotLoadSnapshot snapshot,
        IReadOnlyList<TaskStageRow> rows)
    {
        if (goal.Status is not (BusinessGoalStatus.Planning or BusinessGoalStatus.Executing)
            || string.IsNullOrWhiteSpace(snapshot.FailedStage)
            || string.IsNullOrWhiteSpace(snapshot.LastError))
        {
            return rows;
        }

        return rows
            .Select(row => string.Equals(row.Name, snapshot.FailedStage, StringComparison.Ordinal)
                ? row with
                {
                    Status = TaskStageStatus.Error,
                    Error = snapshot.LastError,
                    StartedAt = row.StartedAt ?? goal.UpdatedAt,
                    UpdatedAt = goal.UpdatedAt,
                }
                : row)
            .ToList();
    }

    private static TaskStageRow Claim(BusinessGoal goal, LotLoadSnapshot snapshot) =>
        new(
            LotLoadStageNames.Claim,
            LotLoadPacketFacts.ClaimResult(snapshot),
            TaskStageStatus.Done,
            goal.CreatedAt,
            goal.CreatedAt,
            null,
            null);

    private static TaskStageRow Parent(BusinessGoal goal, LotLoadSnapshot snapshot, PlanStep? get)
    {
        if (goal.Status == BusinessGoalStatus.Waiting || !snapshot.HasParent)
        {
            return new(
                LotLoadStageNames.Parent,
                "Ждём ИНП родительской ведомости.",
                goal.Status == BusinessGoalStatus.Waiting ? TaskStageStatus.Running : TaskStageStatus.Waiting,
                goal.CreatedAt,
                goal.UpdatedAt,
                null,
                null);
        }

        var doneAt = get?.CreatedAt ?? goal.UpdatedAt;
        return new(
            LotLoadStageNames.Parent,
            "ИНП родительской ведомости получен.",
            TaskStageStatus.Done,
            goal.CreatedAt,
            doneAt,
            null,
            null);
    }

    private static TaskStageRow LotOverlay(
        BusinessGoal goal,
        LotLoadSnapshot snapshot,
        PlanStep? get,
        bool failed,
        bool stopped,
        bool missingPackets)
    {
        if (snapshot.OverlayLotDone)
        {
            return new(
                LotLoadStageNames.LotOverlay,
                "Строка лота записана.",
                TaskStageStatus.Done,
                goal.CreatedAt,
                get?.CreatedAt ?? goal.UpdatedAt,
                null,
                null);
        }

        if (missingPackets && failed)
        {
            return Skipped(LotLoadStageNames.LotOverlay, "Запись лота не выполнялась: пакетов нет.", goal.UpdatedAt);
        }

        return OpenStage(
            goal,
            LotLoadStageNames.LotOverlay,
            "Пишем строку лота.",
            snapshot.HasParent && goal.Status != BusinessGoalStatus.Waiting,
            failed,
            stopped,
            snapshot.LastError,
            goal.UpdatedAt);
    }

    private static TaskStageRow GetBatch(
        BusinessGoal goal,
        LotLoadSnapshot snapshot,
        PlanStep? get,
        GiisStepRequest? request,
        bool goalError,
        string? lastError,
        bool missingPackets,
        bool failed,
        bool stopped)
    {
        if (get is null)
        {
            if (missingPackets && (failed || goal.Status == BusinessGoalStatus.Completed))
            {
                return Skipped(LotLoadStageNames.GetBatch, "Чтение ведомости не выполнялось: пакетов нет.", goal.UpdatedAt);
            }

            if (stopped)
            {
                return Skipped(LotLoadStageNames.GetBatch, "Чтение ведомости не выполнялось: задача остановлена.", goal.UpdatedAt);
            }

            return new(
                LotLoadStageNames.GetBatch,
                "SendGetBatch по ИНП родительской ведомости.",
                TaskStageStatus.Waiting,
                null,
                null,
                null,
                null);
        }

        var status = StepStatus(get, request);
        var error = status == TaskStageStatus.Error
            ? RequestError(request) ?? lastError
            : goalError ? lastError : null;
        if (goalError)
        {
            status = TaskStageStatus.Error;
        }

        var result = status == TaskStageStatus.Done
            ? "Ведомость прочитана в ГИИС."
            : "SendGetBatch по ИНП родительской ведомости.";
        return new(
            LotLoadStageNames.GetBatch,
            result,
            status,
            get.CreatedAt,
            get.UpdatedAt,
            error,
            request?.SeqId);
    }

    private static TaskStageRow Mass(
        BusinessGoal goal,
        LotLoadSnapshot snapshot,
        PlanStep? get,
        bool massError,
        bool failed,
        bool stopped,
        bool missingPackets)
    {
        if (snapshot.ObservedWeightApplied)
        {
            return new(
                LotLoadStageNames.Mass,
                "Масса ведомости в ГИИС сверена с used-weight пакетов.",
                TaskStageStatus.Done,
                get?.UpdatedAt,
                get?.UpdatedAt ?? goal.UpdatedAt,
                null,
                null);
        }

        if (missingPackets && (failed || goal.Status == BusinessGoalStatus.Completed) && get is null)
        {
            return Skipped(LotLoadStageNames.Mass, "Проверка массы не выполнялась: пакетов нет.", goal.UpdatedAt);
        }

        var ready = get?.Status == PlanStepStatus.Completed;
        return OpenStage(
            goal,
            LotLoadStageNames.Mass,
            "Сверяем массу ведомости в ГИИС.",
            ready,
            massError || (failed && ready && !snapshot.OverlayPacketsDone && !missingPackets),
            stopped,
            massError || failed ? snapshot.LastError : null,
            get?.UpdatedAt ?? goal.UpdatedAt);
    }

    private static TaskStageRow Packets(
        BusinessGoal goal,
        LotLoadSnapshot snapshot,
        PlanStep? get,
        IReadOnlyList<PlanStep> sends,
        bool failed,
        bool stopped,
        bool missingPackets)
    {
        if (missingPackets && (failed || goal.Status == BusinessGoalStatus.Completed || snapshot.Packets.Count == 0))
        {
            var error = snapshot.LastError ?? LotLoadPacketFacts.MissingPacketsError(snapshot);
            return new(
                LotLoadStageNames.Packets,
                error ?? "Пакеты не найдены.",
                TaskStageStatus.Error,
                goal.CreatedAt,
                goal.UpdatedAt,
                error,
                null);
        }

        if (snapshot.OverlayPacketsDone)
        {
            var doneAt = sends.Count > 0 ? sends.Min(x => x.CreatedAt) : goal.UpdatedAt;
            var withInp = LotLoadPacketFacts.AlreadyWithInp(snapshot);
            var result = "Записано пакетов: " + snapshot.Packets.Count + ".";
            if (snapshot.DiamondSkippedStateCount > 0)
            {
                result += " Пропущено по статусу 100: " + snapshot.DiamondSkippedStateCount + ".";
            }

            if (withInp == snapshot.Packets.Count && snapshot.Packets.Count > 0)
            {
                result += " У всех пакетов уже есть ИНП.";
            }
            else if (withInp > 0)
            {
                result += " Уже с ИНП: " + withInp + ".";
            }

            return new(
                LotLoadStageNames.Packets,
                result,
                TaskStageStatus.Done,
                get?.UpdatedAt,
                doneAt,
                null,
                null);
        }

        var ready = snapshot.ObservedWeightApplied;
        return OpenStage(
            goal,
            LotLoadStageNames.Packets,
            "Пишем строки пакетов.",
            ready,
            failed && ready,
            stopped,
            failed && ready ? snapshot.LastError : null,
            goal.UpdatedAt);
    }

    private static TaskStageRow Send(
        BusinessGoal goal,
        LotLoadSnapshot snapshot,
        IReadOnlyList<PlanStep> sends,
        IReadOnlyList<GiisStepRequest> requests,
        bool failed,
        bool stopped,
        bool completed,
        bool missingPackets)
    {
        if (sends.Count == 0)
        {
            if (missingPackets)
            {
                return Skipped(LotLoadStageNames.Send, "Регистрация не выполнялась: пакетов нет.", goal.UpdatedAt);
            }

            if ((completed || snapshot.OverlayPacketsDone)
                && snapshot.Packets.Count > 0
                && snapshot.Packets.All(packet => !string.IsNullOrWhiteSpace(packet.Inp)))
            {
                return Skipped(
                    LotLoadStageNames.Send,
                    "Регистрация не нужна: у всех пакетов уже есть ИНП.",
                    goal.UpdatedAt);
            }

            if (failed || stopped)
            {
                return Skipped(
                    LotLoadStageNames.Send,
                    failed ? "Регистрация не выполнялась." : "Регистрация не выполнялась: задача остановлена.",
                    goal.UpdatedAt);
            }

            return OpenStage(
                goal,
                LotLoadStageNames.Send,
                "SendBatch пакетов лота.",
                snapshot.OverlayPacketsDone,
                false,
                stopped,
                null,
                goal.UpdatedAt);
        }

        var started = sends.Min(x => x.CreatedAt);
        var updated = MaxUpdated(sends, requests);
        var requestSeq = requests.OrderByDescending(x => x.UpdatedAt).FirstOrDefault()?.SeqId;
        if (requests.Any(x => x.MessageId is null && x.Status is GiisRequestStatus.New or GiisRequestStatus.Error or GiisRequestStatus.Stopped)
            && requests.All(x => x.MessageId is null))
        {
            var error = requests.Select(RequestError).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
            var status = requests.Any(x => x.Status == GiisRequestStatus.Error)
                ? TaskStageStatus.Error
                : requests.Any(x => x.Status == GiisRequestStatus.Stopped) || stopped
                    ? TaskStageStatus.Error
                    : TaskStageStatus.Running;
            return new(LotLoadStageNames.Send, "SendBatch пакетов лота.", status, started, updated, error, requestSeq);
        }

        if (requests.Any(x => x.MessageId is null && x.Status == GiisRequestStatus.New))
        {
            return new(
                LotLoadStageNames.Send,
                "SendBatch пакетов лота.",
                TaskStageStatus.Running,
                started,
                updated,
                null,
                requestSeq);
        }

        var sendError = requests.Select(RequestError).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)
            && requests.Any(r => r.MessageId is null && r.Status == GiisRequestStatus.Error));
        if (requests.Any(x => x.MessageId is null && x.Status == GiisRequestStatus.Error))
        {
            return new(
                LotLoadStageNames.Send,
                "SendBatch пакетов лота.",
                TaskStageStatus.Error,
                started,
                updated,
                sendError,
                requestSeq);
        }

        return new(
            LotLoadStageNames.Send,
            "Пакеты отправлены в ГИИС: " + sends.Count + ".",
            TaskStageStatus.Done,
            started,
            updated,
            null,
            requestSeq);
    }

    private static TaskStageRow CheckSend(
        BusinessGoal goal,
        LotLoadSnapshot snapshot,
        IReadOnlyList<PlanStep> sends,
        IReadOnlyList<GiisStepRequest> requests,
        bool failed,
        bool stopped,
        bool completed,
        bool missingPackets)
    {
        if (sends.Count == 0)
        {
            if (missingPackets)
            {
                return Skipped(LotLoadStageNames.CheckSend, "Проверка регистрации не выполнялась: пакетов нет.", goal.UpdatedAt);
            }

            if ((completed || snapshot.OverlayPacketsDone)
                && snapshot.Packets.Count > 0
                && snapshot.Packets.All(packet => !string.IsNullOrWhiteSpace(packet.Inp)))
            {
                return Skipped(
                    LotLoadStageNames.CheckSend,
                    "Проверка регистрации не нужна: у всех пакетов уже есть ИНП.",
                    goal.UpdatedAt);
            }

            if (failed || stopped || completed)
            {
                return Skipped(LotLoadStageNames.CheckSend, "Проверка регистрации не выполнялась.", goal.UpdatedAt);
            }

            return new(
                LotLoadStageNames.CheckSend,
                "CheckBatch по отправленным пакетам.",
                TaskStageStatus.Waiting,
                null,
                null,
                null,
                null);
        }

        if (requests.All(x => x.MessageId is null))
        {
            return new(
                LotLoadStageNames.CheckSend,
                "CheckBatch по отправленным пакетам.",
                TaskStageStatus.Waiting,
                null,
                null,
                null,
                null);
        }

        var started = requests.Where(x => x.MessageId is not null).Min(x => x.CreatedAt);
        var updated = MaxUpdated(sends, requests);
        var requestSeq = requests.OrderByDescending(x => x.UpdatedAt).FirstOrDefault()?.SeqId;
        if (sends.Any(x => x.Status is PlanStepStatus.Failed) || requests.Any(x => x.Status == GiisRequestStatus.Error))
        {
            return new(
                LotLoadStageNames.CheckSend,
                "CheckBatch по отправленным пакетам.",
                TaskStageStatus.Error,
                started,
                updated,
                requests.Select(RequestError).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? snapshot.LastError,
                requestSeq);
        }

        if (sends.Any(x => x.Status is PlanStepStatus.Planned or PlanStepStatus.Dispatched)
            || requests.Any(x => x.Status is GiisRequestStatus.SentToProxy or GiisRequestStatus.Processing))
        {
            return new(
                LotLoadStageNames.CheckSend,
                "CheckBatch по отправленным пакетам.",
                stopped ? TaskStageStatus.Error : TaskStageStatus.Running,
                started,
                updated,
                stopped ? "Остановлено оператором." : null,
                requestSeq);
        }

        if (sends.All(x => x.Status is PlanStepStatus.Completed or PlanStepStatus.PartialSuccess))
        {
            var withInp = LotLoadPacketFacts.AlreadyWithInp(snapshot);
            return new(
                LotLoadStageNames.CheckSend,
                "Регистрация проверена. Пакетов с ИНП: " + withInp + " из " + snapshot.Packets.Count + ".",
                TaskStageStatus.Done,
                started,
                updated,
                null,
                requestSeq);
        }

        return OpenStage(
            goal,
            LotLoadStageNames.CheckSend,
            "CheckBatch по отправленным пакетам.",
            true,
            failed,
            stopped,
            snapshot.LastError,
            updated);
    }

    private static TaskStageRow Lookup(
        BusinessGoal goal,
        LotLoadSnapshot snapshot,
        IReadOnlyList<PlanStep> sends,
        IReadOnlyList<PlanStep> lookups,
        IReadOnlyList<GiisStepRequest> requests,
        bool lookupError,
        bool completed,
        bool failed,
        bool stopped,
        bool missingPackets)
    {
        if (lookups.Count == 0)
        {
            if (missingPackets)
            {
                return Skipped(LotLoadStageNames.Lookup, "Сверка номеров не выполнялась: пакетов нет.", goal.UpdatedAt);
            }

            var sendClosed = sends.Count > 0
                && sends.All(x => x.Status is PlanStepStatus.Completed or PlanStepStatus.PartialSuccess or PlanStepStatus.Failed);
            var allInp = snapshot.Packets.Count > 0 && snapshot.Packets.All(p => !string.IsNullOrWhiteSpace(p.Inp));
            var skipped = snapshot.ChildLookupDone
                || completed
                || (sendClosed && allInp)
                || (sends.Count == 0 && allInp && (completed || snapshot.OverlayPacketsDone))
                || failed
                || stopped;
            if (skipped)
            {
                var reason = allInp && sends.Count == 0
                    ? "Сверка номеров не нужна: у всех пакетов уже есть ИНП."
                    : "Сверка номеров не понадобилась.";
                return Skipped(LotLoadStageNames.Lookup, reason, goal.UpdatedAt);
            }

            return new(
                LotLoadStageNames.Lookup,
                "Читаем детей ведомости, если регистрация неполная.",
                TaskStageStatus.Waiting,
                null,
                null,
                null,
                null);
        }

        var started = lookups.Min(x => x.CreatedAt);
        var updated = MaxUpdated(lookups, requests);
        var requestSeq = requests.OrderByDescending(x => x.UpdatedAt).FirstOrDefault()?.SeqId;
        if (lookupError || lookups.Any(x => x.Status == PlanStepStatus.Failed) || requests.Any(x => x.Status == GiisRequestStatus.Error))
        {
            return new(
                LotLoadStageNames.Lookup,
                "Читаем детей ведомости, если регистрация неполная.",
                TaskStageStatus.Error,
                started,
                updated,
                requests.Select(RequestError).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? snapshot.LastError,
                requestSeq);
        }

        if (snapshot.ChildLookupDone || lookups.All(x => x.Status is PlanStepStatus.Completed or PlanStepStatus.PartialSuccess))
        {
            return new(
                LotLoadStageNames.Lookup,
                "Дети ведомости прочитаны.",
                TaskStageStatus.Done,
                started,
                updated,
                null,
                requestSeq);
        }

        return new(
            LotLoadStageNames.Lookup,
            "Читаем детей ведомости, если регистрация неполная.",
            stopped ? TaskStageStatus.Error : TaskStageStatus.Running,
            started,
            updated,
            stopped ? "Остановлено оператором." : null,
            requestSeq);
    }

    private static TaskStageRow Close(BusinessGoal goal, LotLoadSnapshot snapshot)
    {
        var status = goal.Status switch
        {
            BusinessGoalStatus.Completed => TaskStageStatus.Done,
            BusinessGoalStatus.Failed => TaskStageStatus.Error,
            BusinessGoalStatus.Stopped => TaskStageStatus.Error,
            _ => TaskStageStatus.Waiting,
        };
        var error = goal.Status is BusinessGoalStatus.Failed or BusinessGoalStatus.Stopped
            ? snapshot.LastError ?? (goal.Status == BusinessGoalStatus.Stopped ? "Остановлено оператором." : null)
            : null;
        var missing = LotLoadPacketFacts.MissingPacketsError(snapshot);
        string result;
        if (goal.Status == BusinessGoalStatus.Completed && missing is not null)
        {
            result = missing + " Регистрация не выполнялась.";
            status = TaskStageStatus.Error;
            error = missing;
        }
        else if (goal.Status == BusinessGoalStatus.Completed)
        {
            var withInp = LotLoadPacketFacts.AlreadyWithInp(snapshot);
            result = withInp == snapshot.Packets.Count && snapshot.Packets.Count > 0
                ? "Все пакеты с ИНП. Задача закрыта."
                : "Задача закрыта.";
        }
        else if (goal.Status == BusinessGoalStatus.Failed)
        {
            result = snapshot.LastError ?? "Задача закрыта с ошибкой.";
        }
        else if (goal.Status == BusinessGoalStatus.Stopped)
        {
            result = "Остановлено оператором.";
        }
        else
        {
            result = "Задача ещё не закрыта.";
        }

        return new(
            LotLoadStageNames.Close,
            result,
            status,
            status == TaskStageStatus.Waiting ? null : goal.UpdatedAt,
            status == TaskStageStatus.Waiting ? null : goal.UpdatedAt,
            error,
            null);
    }

    private static TaskStageRow OpenStage(
        BusinessGoal goal,
        string name,
        string result,
        bool ready,
        bool error,
        bool stopped,
        string? lastError,
        DateTimeOffset updatedAt)
    {
        if (error)
        {
            return new(name, result, TaskStageStatus.Error, updatedAt, goal.UpdatedAt, lastError, null);
        }

        if (stopped && ready)
        {
            return new(name, result, TaskStageStatus.Error, updatedAt, goal.UpdatedAt, "Остановлено оператором.", null);
        }

        if (ready && goal.Status is BusinessGoalStatus.Planning or BusinessGoalStatus.Executing)
        {
            return new(name, result, TaskStageStatus.Running, updatedAt, goal.UpdatedAt, null, null);
        }

        return new(name, result, TaskStageStatus.Waiting, null, null, null, null);
    }

    private static TaskStageRow Skipped(string name, string result, DateTimeOffset updatedAt) =>
        new(name, result, TaskStageStatus.Skipped, null, updatedAt, null, null);

    private static TaskStageStatus StepStatus(PlanStep step, GiisStepRequest? request)
    {
        if (step.Status == PlanStepStatus.Failed || request?.Status == GiisRequestStatus.Error)
        {
            return TaskStageStatus.Error;
        }

        if (step.Status is PlanStepStatus.Completed or PlanStepStatus.PartialSuccess
            || request?.Status is GiisRequestStatus.Success or GiisRequestStatus.PartialSuccess)
        {
            return TaskStageStatus.Done;
        }

        if (request?.Status == GiisRequestStatus.Stopped || step.Status == PlanStepStatus.Skipped)
        {
            return TaskStageStatus.Error;
        }

        return TaskStageStatus.Running;
    }

    private static GiisStepRequest? RequestOf(PlanStep? step, IReadOnlyDictionary<Guid, GiisStepRequest> requests) =>
        step is not null && requests.TryGetValue(step.Id, out var request) ? request : null;

    private static DateTimeOffset MaxUpdated(IReadOnlyList<PlanStep> steps, IReadOnlyList<GiisStepRequest> requests)
    {
        var stepAt = steps.Max(x => x.UpdatedAt);
        return requests.Count == 0 ? stepAt : new[] { stepAt, requests.Max(x => x.UpdatedAt) }.Max();
    }

    private static string? RequestError(GiisStepRequest? request)
    {
        if (request is null)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(request.ErrorInfoJson))
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(request.ErrorInfoJson);
                if (doc.RootElement.TryGetProperty("message", out var message))
                {
                    return message.GetString();
                }
            }
            catch (System.Text.Json.JsonException)
            {
            }

            return request.ErrorInfoJson;
        }

        return request.ErrorCode;
    }

    private static bool Contains(string? text, string fragment) =>
        !string.IsNullOrWhiteSpace(text) && text.Contains(fragment, StringComparison.OrdinalIgnoreCase);
}

using Flux.Application.LotLoad;
using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.UnitTests;

public class LotLoadTaskStagesTests
{
    [Fact]
    public void AfterGet_MassIsRunningAndPacketsWait()
    {
        var goal = Goal(BusinessGoalStatus.Executing);
        var snapshot = new LotLoadSnapshot
        {
            TaskGuid = "task",
            LotGuid = "lot",
            ParentInp = "UIN",
            OverlayLotDone = true,
        };
        var get = new PlanStep
        {
            Id = Guid.NewGuid(),
            BusinessGoalId = goal.Id,
            MethodName = GiisMethodPair.SendGetBatch,
            Status = PlanStepStatus.Completed,
            CreatedAt = goal.CreatedAt.AddMinutes(1),
            UpdatedAt = goal.CreatedAt.AddMinutes(2),
        };

        var rows = LotLoadTaskStages.Build(goal, snapshot, [get], new Dictionary<Guid, GiisStepRequest>());

        Assert.Equal(TaskStageStatus.Done, Stage(rows, "Чтение ведомости в ГИИС").Status);
        Assert.Equal(TaskStageStatus.Running, Stage(rows, "Проверка массы").Status);
        Assert.Equal(TaskStageStatus.Waiting, Stage(rows, "Запись пакетов в CADAS").Status);
        Assert.Equal(TaskStageStatus.Waiting, Stage(rows, "Регистрация пакетов").Status);
    }

    [Fact]
    public void Waiting_ParentIsRunning()
    {
        var goal = Goal(BusinessGoalStatus.Waiting);
        var rows = LotLoadTaskStages.Build(
            goal,
            new LotLoadSnapshot { TaskGuid = "task", LotGuid = "lot" },
            [],
            new Dictionary<Guid, GiisStepRequest>());

        Assert.Equal(TaskStageStatus.Running, Stage(rows, "Родительская ведомость").Status);
        Assert.Equal(TaskStageStatus.Waiting, Stage(rows, "Чтение ведомости в ГИИС").Status);
    }

    [Fact]
    public void MassFailure_MarksMassAndClose()
    {
        var goal = Goal(BusinessGoalStatus.Failed);
        var snapshot = new LotLoadSnapshot
        {
            TaskGuid = "task",
            LotGuid = "lot",
            ParentInp = "UIN",
            OverlayLotDone = true,
            LastError = "Массы в ГИИС недостаточно для создания ИНП",
        };
        var get = new PlanStep
        {
            Id = Guid.NewGuid(),
            MethodName = GiisMethodPair.SendGetBatch,
            Status = PlanStepStatus.Completed,
            CreatedAt = goal.CreatedAt,
            UpdatedAt = goal.UpdatedAt,
        };

        var rows = LotLoadTaskStages.Build(goal, snapshot, [get], new Dictionary<Guid, GiisStepRequest>());

        Assert.Equal(TaskStageStatus.Error, Stage(rows, "Проверка массы").Status);
        Assert.Contains("Массы", Stage(rows, "Проверка массы").Error, StringComparison.Ordinal);
        Assert.Equal(TaskStageStatus.Error, Stage(rows, "Закрытие задачи").Status);
    }

    [Fact]
    public void TickFailure_MarksFailedStageWhileGoalKeepsExecuting()
    {
        var goal = Goal(BusinessGoalStatus.Executing);
        var snapshot = new LotLoadSnapshot
        {
            TaskGuid = "task",
            LotGuid = "lot",
            ParentInp = "UIN",
            OverlayLotDone = true,
            LastError = "SqlException: неверный тип параметра Weight",
            FailedStage = LotLoadStageNames.Packets,
        };
        var get = new PlanStep
        {
            Id = Guid.NewGuid(),
            MethodName = GiisMethodPair.SendGetBatch,
            Status = PlanStepStatus.Completed,
            CreatedAt = goal.CreatedAt,
            UpdatedAt = goal.UpdatedAt,
        };

        var rows = LotLoadTaskStages.Build(goal, snapshot, [get], new Dictionary<Guid, GiisStepRequest>());

        Assert.Equal(TaskStageStatus.Running, Stage(rows, "Проверка массы").Status);
        Assert.Equal(TaskStageStatus.Error, Stage(rows, "Запись пакетов в CADAS").Status);
        Assert.Contains("Weight", Stage(rows, "Запись пакетов в CADAS").Error, StringComparison.Ordinal);
        Assert.Equal(TaskStageStatus.Waiting, Stage(rows, "Закрытие задачи").Status);
    }

    private static TaskStageRow Stage(IReadOnlyList<TaskStageRow> rows, string name) =>
        rows.Single(x => x.Name == name);

    private static BusinessGoal Goal(BusinessGoalStatus status) => new()
    {
        Id = Guid.NewGuid(),
        GoalType = GoalTypes.LotLoad,
        Status = status,
        CreatedAt = new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero),
        UpdatedAt = new DateTimeOffset(2026, 12, 22, 10, 5, 0, TimeSpan.Zero),
        TargetParamsJson = "{}",
    };
}

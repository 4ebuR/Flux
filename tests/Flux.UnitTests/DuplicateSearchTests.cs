using System.IO.Compression;
using System.Text;
using Flux.Application.Giis;
using Flux.Application.Ports;
using Flux.Domain;
using Flux.Domain.Entities;
using Flux.Domain.Enums;

namespace Flux.UnitTests;

public class DuplicateSearchRowsTests
{
    [Fact]
    public void Collect_KeepsOnlyRepeatedDescriptions()
    {
        var rows = DuplicateSearchRows.Collect(
        [
            new("1001", "A", "Первый", 40000),
            new("1002", "B", "Один", 20000),
            new("1001", "C", "Второй", 20000),
        ]);

        Assert.Equal(2, rows.Count);
        Assert.Equal(["1001", "1001"], rows.Select(x => x.Description).ToArray());
        Assert.Equal(2m, rows[0].WeightCt);
        Assert.Equal(1m, rows[1].WeightCt);
    }

    [Fact]
    public void Collect_OrdersByNumericPacketNumber()
    {
        var rows = DuplicateSearchRows.Collect(
        [
            new("10", "A", "Десять", 20000),
            new("2", "B", "Два", 20000),
            new("10", "C", "Десять ещё", 20000),
            new("2", "D", "Два ещё", 20000),
        ]);

        Assert.Equal(["2", "2", "10", "10"], rows.Select(x => x.Description).ToArray());
    }

    [Fact]
    public void Apply_MarksMatchOtherAndEmpty()
    {
        var rows = new List<DuplicateSearchRow>
        {
            new() { Description = "1001", Uin = "A" },
            new() { Description = "1001", Uin = "B" },
            new() { Description = "1002", Uin = "C" },
            new() { Description = "1003", Uin = "D" },
        };
        DuplicateSearchCadas.Apply(rows, new Dictionary<string, string?>
        {
            ["1001"] = "A",
            ["1002"] = null,
        });

        Assert.Equal(DuplicateSearchCadas.Match, rows[0].CadasMatch);
        Assert.Equal("A", rows[0].CadasInp);
        Assert.Equal(DuplicateSearchCadas.Other, rows[1].CadasMatch);
        Assert.Equal(DuplicateSearchCadas.Empty, rows[2].CadasMatch);
        Assert.Null(rows[2].CadasInp);
        Assert.Equal(DuplicateSearchCadas.None, rows[3].CadasMatch);
        Assert.False(rows[3].CadasFound);
    }

    [Fact]
    public void Apply_MatchesLeadingZerosToIntNumber()
    {
        var rows = new List<DuplicateSearchRow>
        {
            new() { Description = "010", Uin = "A" },
            new() { Description = "abc", Uin = "B" },
        };
        DuplicateSearchCadas.Apply(rows, new Dictionary<string, string?>
        {
            ["10"] = "A",
        });

        Assert.Equal(DuplicateSearchCadas.Match, rows[0].CadasMatch);
        Assert.Equal(DuplicateSearchCadas.None, rows[1].CadasMatch);
    }

    [Fact]
    public void FileName_UsesSetSuffixForStatement()
    {
        Assert.Equal("SET1_set.xlsx", DuplicateSearchSnapshot.FileNameFor("setId", "SET1"));
        Assert.Equal("UIN1.xlsx", DuplicateSearchSnapshot.FileNameFor("uin", "UIN1"));
        Assert.Equal("SET1_set_packets.xlsx", DuplicateSearchSnapshot.PacketFileNameFor("setId", "SET1"));
        Assert.Equal("UIN1_packets.xlsx", DuplicateSearchSnapshot.PacketFileNameFor("uin", "UIN1"));
    }

    [Fact]
    public void Find_KeepsTypedOrderAndMarksDuplicates()
    {
        PacketLookup? lookup = DuplicateSearchPackets.Find(
            [
                new("1001", "B", "Второй", 20000),
                new("1002", "C", "Один", 40000),
                new("1001", "A", "Первый", 40000),
                new("1003", "D", "Третий", 20000),
            ],
            " 1002, 1001 , ,1001, 1009 ");

        Assert.NotNull(lookup);
        Assert.Equal(["1002", "1001", "1001"], lookup.Found.Select(x => x.Description).ToArray());
        Assert.Equal(["C", "A", "B"], lookup.Found.Select(x => x.Uin).ToArray());
        Assert.False(lookup.Found[0].Duplicate);
        Assert.True(lookup.Found[1].Duplicate);
        Assert.Equal(2m, lookup.Found[0].WeightCt);
        Assert.Equal(["1009"], lookup.Missing.ToArray());
        Assert.Null(DuplicateSearchPackets.Find([], " , "));
    }

    [Fact]
    public void Dismissed_RoundTripsInSnapshot()
    {
        var json = new DuplicateSearchSnapshot { Key = "uin", Value = "UIN1", Dismissed = true }.ToJson();
        var snapshot = DuplicateSearchSnapshot.FromJson(json);
        Assert.True(snapshot.Dismissed);
        Assert.False(DuplicateSearchSnapshot.FromJson("{\"key\":\"uin\"}").Dismissed);
    }
}

public class GiisDurationTextTests
{
    [Theory]
    [InlineData(4.2, "4,2 с")]
    [InlineData(45, "45 с")]
    [InlineData(2509, "41 мин 49 с")]
    [InlineData(3661, "1 ч 1 мин 1 с")]
    public void Format_UsesSecondsThenMinutesThenHours(double seconds, string text)
    {
        Assert.Equal(text, GiisDurationText.Format(TimeSpan.FromSeconds(seconds)));
    }
}

public class DuplicateSearchWorkbookTests
{
    [Fact]
    public void Build_ContainsPacketNumber()
    {
        var bytes = DuplicateSearchWorkbook.Build(
        [
            new DuplicateSearchRow { Description = "1001", Uin = "A", Name = "Имя", WeightCt = 1.5m },
        ]);

        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        using var reader = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open(), Encoding.UTF8);
        var sheet = reader.ReadToEnd();
        Assert.Contains("1001", sheet, StringComparison.Ordinal);
        Assert.Contains("1.5", sheet, StringComparison.Ordinal);
        Assert.Contains("ИНП CADAS", sheet, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_FillsMatchRow()
    {
        var bytes = DuplicateSearchWorkbook.Build(
        [
            new DuplicateSearchRow
            {
                Description = "1001",
                Uin = "A",
                CadasInp = "A",
                CadasMatch = DuplicateSearchCadas.Match,
                Name = "Имя",
                WeightCt = 1.5m,
            },
        ]);

        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        using var reader = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open(), Encoding.UTF8);
        var sheet = reader.ReadToEnd();
        Assert.Contains("s=\"2\"", sheet, StringComparison.Ordinal);
        Assert.Contains(">A<", sheet, StringComparison.Ordinal);
    }
}

public class DuplicateSearchPlannerTests
{
    [Fact]
    public async Task SetKey_CreatesGetBatchFirst()
    {
        var fx = new SearchFakes();
        var goal = Goal("setId", "SET1");
        await fx.Planner.ProgressAsync(goal);

        var request = Assert.Single(fx.Requests.Items);
        Assert.Equal(GiisMethodPair.SendGetBatch, request.MethodName);
        Assert.Equal("SET1", request.SourceDocument);
        Assert.Contains("\"size\":500", fx.Steps.Items[0].PlannedParamsJson, StringComparison.Ordinal);
        Assert.Contains("\"setId\":\"SET1\"", fx.Steps.Items[0].PlannedParamsJson, StringComparison.Ordinal);
        Assert.Equal(BusinessGoalStatus.Executing, goal.Status);
    }

    [Fact]
    public async Task SetKey_SecondPageBeforeHierarchy()
    {
        var fx = new SearchFakes();
        var goal = Goal("setId", "SET1");
        fx.Steps.Items.Add(Done(
            goal.Id,
            GiisMethodPair.SendGetBatch,
            """{"setId":"SET1","page":1,"size":500}""",
            """{"pages":2,"batches":[{"uin":"PARTY"}]}"""));

        await fx.Planner.ProgressAsync(goal);

        Assert.Equal(2, fx.Steps.Items.Count);
        Assert.Equal(GiisMethodPair.SendGetBatch, fx.Steps.Items[1].MethodName);
        Assert.Contains("\"page\":2", fx.Steps.Items[1].PlannedParamsJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UinKey_CreatesHierarchyOnly()
    {
        var fx = new SearchFakes();
        var goal = Goal("uin", "PARTY");
        await fx.Planner.ProgressAsync(goal);

        var step = Assert.Single(fx.Steps.Items);
        Assert.Equal(GiisMethodPair.SendGetBatchHierarchy, step.MethodName);
        Assert.Contains("\"relation\":\"child\"", step.PlannedParamsJson, StringComparison.Ordinal);
        Assert.Contains("\"size\":500", step.PlannedParamsJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Hierarchy_FollowsPages()
    {
        var fx = new SearchFakes();
        var goal = Goal("uin", "PARTY");
        fx.Steps.Items.Add(Done(
            goal.Id,
            GiisMethodPair.SendGetBatchHierarchy,
            """{"uin":"PARTY","relation":"child","page":1,"size":500}""",
            """{"pages":2,"batches":[{"uin":"C","description":"1001"}]}"""));

        await fx.Planner.ProgressAsync(goal);

        Assert.Equal(2, fx.Steps.Items.Count);
        Assert.Contains("\"page\":2", fx.Steps.Items[1].PlannedParamsJson, StringComparison.Ordinal);
        Assert.Equal(BusinessGoalStatus.Executing, goal.Status);
    }

    [Fact]
    public async Task CompletedPages_KeepDuplicateRows()
    {
        var fx = new SearchFakes();
        var goal = Goal("uin", "PARTY");
        fx.Steps.Items.Add(Done(
            goal.Id,
            GiisMethodPair.SendGetBatchHierarchy,
            """{"uin":"PARTY","relation":"child","page":1,"size":500}""",
            """{"pages":1,"batches":[{"uin":"A","name":"А","description":"1001","weight":40000},{"uin":"B","name":"Б","description":"1001","weight":20000},{"uin":"C","name":"В","description":"9","weight":20000}]}"""));

        await fx.Planner.ProgressAsync(goal);

        Assert.Equal(BusinessGoalStatus.Completed, goal.Status);
        var snapshot = DuplicateSearchSnapshot.FromJson(goal.TargetParamsJson);
        Assert.True(snapshot.Ready);
        Assert.Equal(2, snapshot.Rows.Count);
        Assert.All(snapshot.Rows, x => Assert.Equal("1001", x.Description));
        Assert.Equal(DuplicateSearchCadas.Match, snapshot.Rows.Single(x => x.Uin == "A").CadasMatch);
        Assert.Equal(DuplicateSearchCadas.Other, snapshot.Rows.Single(x => x.Uin == "B").CadasMatch);
        Assert.Equal("A", snapshot.Rows[0].CadasInp);
    }

    [Fact]
    public async Task InFlight_DoesNotEnqueue()
    {
        var fx = new SearchFakes();
        var goal = Goal("uin", "PARTY");
        fx.Steps.Items.Add(new PlanStep
        {
            Id = Guid.NewGuid(),
            BusinessGoalId = goal.Id,
            MethodName = GiisMethodPair.SendGetBatchHierarchy,
            PlannedParamsJson = """{"uin":"PARTY","relation":"child","page":1,"size":500}""",
            Status = PlanStepStatus.Dispatched,
        });

        await fx.Planner.ProgressAsync(goal);

        Assert.Single(fx.Steps.Items);
        Assert.Equal(BusinessGoalStatus.Executing, goal.Status);
    }

    [Fact]
    public async Task FailedStep_StopsSearch()
    {
        var fx = new SearchFakes();
        var goal = Goal("setId", "SET1");
        fx.Steps.Items.Add(new PlanStep
        {
            Id = Guid.NewGuid(),
            BusinessGoalId = goal.Id,
            MethodName = GiisMethodPair.SendGetBatch,
            PlannedParamsJson = """{"setId":"SET1","page":1,"size":500}""",
            Status = PlanStepStatus.Failed,
        });

        await fx.Planner.ProgressAsync(goal);

        Assert.Single(fx.Steps.Items);
        Assert.Equal(BusinessGoalStatus.Failed, goal.Status);
        Assert.Contains("ошибк", DuplicateSearchSnapshot.FromJson(goal.TargetParamsJson).Error, StringComparison.OrdinalIgnoreCase);
    }

    private static BusinessGoal Goal(string key, string value) => new()
    {
        Id = Guid.NewGuid(),
        GoalType = GoalTypes.DuplicateSearch,
        Status = BusinessGoalStatus.Executing,
        SourceDocument = value,
        TargetParamsJson = new DuplicateSearchSnapshot { Key = key, Value = value }.ToJson(),
    };

    private static PlanStep Done(Guid goalId, string method, string planned, string observed) => new()
    {
        Id = Guid.NewGuid(),
        BusinessGoalId = goalId,
        MethodName = method,
        PlannedParamsJson = planned,
        ObservedResultJson = observed,
        Status = PlanStepStatus.Completed,
    };

    private sealed class SearchFakes
    {
        public StepList Steps { get; } = new();

        public RequestList Requests { get; } = new();

        public DuplicateSearchPlanner Planner { get; }

        public SearchFakes()
        {
            Planner = new DuplicateSearchPlanner(Steps, Requests, new PacketCodes(), new FixedClock());
        }
    }

    private sealed class PacketCodes : ICadasDiamondPacket
    {
        public Task<IReadOnlyDictionary<string, string?>> GetDmdkCodesAsync(
            IReadOnlyCollection<string> numbers,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<string, string?>>(
                new Dictionary<string, string?>(StringComparer.Ordinal) { ["1001"] = "A" });
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => new(2026, 12, 16, 0, 0, 0, TimeSpan.Zero);
    }

    private sealed class StepList : IPlanStepRepository
    {
        public List<PlanStep> Items { get; } = [];

        public Task AddAsync(PlanStep step, CancellationToken cancellationToken = default)
        {
            Items.Add(step);
            return Task.CompletedTask;
        }

        public Task AddRangeAsync(IEnumerable<PlanStep> steps, CancellationToken cancellationToken = default)
        {
            Items.AddRange(steps);
            return Task.CompletedTask;
        }

        public Task<PlanStep?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(x => x.Id == id));

        public Task<IReadOnlyList<PlanStep>> ListByGoalIdsAsync(
            IReadOnlyCollection<Guid> businessGoalIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PlanStep>>([]);

        public Task<IReadOnlyList<PlanStep>> ListByGoalIdAsync(Guid businessGoalId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PlanStep>>(Items.Where(x => x.BusinessGoalId == businessGoalId).ToList());

        public Task UpdateAsync(PlanStep step, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class RequestList : IGiisRequestRepository
    {
        public List<GiisRequest> Items { get; } = [];

        public Task AddAsync(GiisRequest request, CancellationToken cancellationToken = default)
        {
            Items.Add(request);
            return Task.CompletedTask;
        }

        public Task<GiisRequest?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public Task<GiisRequest?> GetBySeqIdAsync(long seqId, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public Task<GiisRequestArchive?> GetArchiveBySeqIdAsync(long seqId, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public Task<IReadOnlyList<GiisRequest>> ListReadyToSendAsync(int take, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public Task<IReadOnlyList<GiisRequest>> ListDueForCheckAsync(DateTimeOffset utcNow, int take, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public Task<GiisRequest?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public Task UpdateAsync(GiisRequest request, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public Task<int> ArchiveTerminalAsync(int take, DateTimeOffset utcNow, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public Task<IReadOnlyList<GiisRequest>> ListForScreenAsync(GiisQueueFilter filter, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public Task<IReadOnlyList<GiisRequestArchive>> ListArchiveForScreenAsync(GiisQueueFilter filter, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public Task<IReadOnlyList<string>> ListSourceDocumentsAsync(string fragment, int take, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public Task<IReadOnlyDictionary<GiisRequestStatus, int>> CountByMethodAsync(string? methodName, bool? isManual = null, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public Task AddErrorAsync(GiisRequestError error, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();

        public Task<IReadOnlyList<GiisStepRequest>> ListByPlanStepIdsAsync(
            IReadOnlyCollection<Guid> planStepIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GiisStepRequest>>([]);

        public Task<IReadOnlyList<GiisRequestError>> ListErrorsAsync(Guid gisRequestId, CancellationToken cancellationToken = default) =>
            throw new NotImplementedException();
    }
}

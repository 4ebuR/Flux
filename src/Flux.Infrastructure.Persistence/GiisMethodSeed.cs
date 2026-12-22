using Flux.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Flux.Infrastructure.Persistence;

/// <summary>
/// Начальные данные каталога giis_method для MVP LotLoad.
/// </summary>
internal static class GiisMethodSeed
{
    /// <summary>
    /// Добавляет seed-данные методов GIIS в модель EF.
    /// </summary>
    public static void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<GiisMethod>().HasData(
            new GiisMethod
            {
                MethodName = "SendBatch",
                IsMutating = true,
                // Как SendBatchPackSize у алмазов. LoadLot сейчас PositionsBatchSize = 30.
                MaxObjects = 50,
                MaxXmlSize = 524000,
                ConstraintsJson =
                    """{"weight_unit_multiplier":20000,"unit":"CTM","supports_parentList":true,"source":"documented+empirical"}""",
            },
            new GiisMethod
            {
                MethodName = "CheckBatch",
                IsMutating = false,
                MaxObjects = null,
                MaxXmlSize = null,
                ConstraintsJson = """{"source":"documented"}""",
            },
            new GiisMethod
            {
                MethodName = "SendGetBatch",
                IsMutating = false,
                MaxObjects = 50, // тот же потолок пачки, что у SendBatch
                MaxXmlSize = null,
                ConstraintsJson =
                    """{"weight_unit_multiplier":20000,"unit":"CTM","source":"empirical","purpose":"preflight_parent_weight"}""",
            },
            new GiisMethod
            {
                MethodName = "CheckGetBatch",
                IsMutating = false,
                MaxObjects = null,
                MaxXmlSize = null,
                ConstraintsJson = """{"source":"documented"}""",
            },
            new GiisMethod
            {
                MethodName = "SendGetBatchHierarchy",
                IsMutating = false,
                MaxObjects = null,
                MaxXmlSize = null,
                ConstraintsJson = """{"source":"documented","keys":["UIN_INP"],"relation":["child","parent"]}""",
            },
            new GiisMethod
            {
                MethodName = "CheckGetBatchHierarchy",
                IsMutating = false,
                MaxObjects = null,
                MaxXmlSize = null,
                ConstraintsJson = """{"source":"documented"}""",
            },
            new GiisMethod
            {
                MethodName = "SendBatchEdit",
                IsMutating = true,
                MaxObjects = 100,
                MaxXmlSize = 524000,
                ConstraintsJson = """{"source":"documented","keeps_uin":true}""",
            },
            new GiisMethod
            {
                MethodName = "CheckBatchEdit",
                IsMutating = false,
                MaxObjects = null,
                MaxXmlSize = null,
                ConstraintsJson = """{"source":"documented"}""",
            },
            new GiisMethod
            {
                MethodName = "SendBatchReclassification",
                IsMutating = true,
                MaxObjects = 100,
                MaxXmlSize = 524000,
                ConstraintsJson = """{"source":"documented","new_uin":true,"parent_terminal":true}""",
            },
            new GiisMethod
            {
                MethodName = "CheckBatchReclassification",
                IsMutating = false,
                MaxObjects = null,
                MaxXmlSize = null,
                ConstraintsJson = """{"source":"documented"}""",
            });
    }
}

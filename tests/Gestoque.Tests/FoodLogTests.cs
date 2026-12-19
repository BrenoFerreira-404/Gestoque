using Gestoque.Application.Features.Nutrition;
using Gestoque.Domain.Entities;
using Gestoque.Domain.Nutrition;
using Gestoque.Infrastructure.Data;
using Gestoque.Infrastructure.Nutrition;
using Gestoque.Infrastructure.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gestoque.Tests;

/// <summary>Regras puras de filtro (sem banco).</summary>
public class FoodLogFilterTests
{
    private static FoodLogEntry Entry(string date, MealType meal, decimal protein, decimal kcal = 100m)
    {
        FoodLogEntry entry = new() { Date = DateOnly.Parse(date), Meal = meal, FoodName = "x", FoodId = "x" };
        entry.SetNutrients(new NutrientProfile(kcal, protein, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m));
        return entry;
    }

    private static readonly NutrientCondition ProteinOver100 = new(NutrientKind.Protein, ComparisonOperator.GreaterThan, 100m);

    [Fact]
    public void NoFilters_ShouldReturnEverything()
    {
        List<FoodLogEntry> all = new() { Entry("2026-12-01", MealType.Almoco, 10m), Entry("2026-12-02", MealType.Jantar, 20m) };

        Assert.Equal(2, FoodLogFilter.Apply(all, null, null, FilterScope.PerEntry).Count);
        Assert.Equal(2, FoodLogFilter.Apply(all, new List<MealType>(), new List<NutrientCondition>(), FilterScope.PerDay).Count);
    }

    [Fact]
    public void MealFilter_ShouldKeepOnlySelectedMeals()
    {
        List<FoodLogEntry> all = new()
        {
            Entry("2026-12-01", MealType.Almoco, 10m),
            Entry("2026-12-01", MealType.Jantar, 20m),
            Entry("2026-12-02", MealType.CafeDaManha, 30m)
        };

        List<FoodLogEntry> result = FoodLogFilter.Apply(all, new[] { MealType.Almoco, MealType.Jantar }, null, FilterScope.PerEntry);

        Assert.Equal(2, result.Count);
        Assert.DoesNotContain(result, entry => entry.Meal == MealType.CafeDaManha);
    }

    [Fact]
    public void PerEntry_ProteinOver100_ShouldMatchSingleRecordsOnly()
    {
        List<FoodLogEntry> all = new()
        {
            Entry("2026-12-01", MealType.Almoco, 101m),
            Entry("2026-12-01", MealType.Jantar, 100m),   // 100 não é > 100
            Entry("2026-12-02", MealType.Jantar, 60m),
            Entry("2026-12-02", MealType.Almoco, 60m)     // somam 120, mas por registro não passam
        };

        List<FoodLogEntry> result = FoodLogFilter.Apply(all, null, new[] { ProteinOver100 }, FilterScope.PerEntry);

        Assert.Single(result);
        Assert.Equal(101m, result[0].ProteinG);
    }

    [Fact]
    public void PerDay_ProteinOver100_ShouldSumTheDayAndKeepItsEntries()
    {
        List<FoodLogEntry> all = new()
        {
            Entry("2026-12-01", MealType.Almoco, 40m),
            Entry("2026-12-01", MealType.Jantar, 61m),   // dia 1 = 101 -> passa
            Entry("2026-12-02", MealType.Almoco, 50m),
            Entry("2026-12-02", MealType.Jantar, 50m)    // dia 2 = 100 -> não passa
        };

        List<FoodLogEntry> result = FoodLogFilter.Apply(all, null, new[] { ProteinOver100 }, FilterScope.PerDay);

        Assert.Equal(2, result.Count);
        Assert.All(result, entry => Assert.Equal(new DateOnly(2026, 12, 1), entry.Date));
    }

    [Fact]
    public void PerDay_WithMealFilter_ShouldSumOnlyFilteredMeals()
    {
        List<FoodLogEntry> all = new()
        {
            Entry("2026-12-01", MealType.Almoco, 60m),
            Entry("2026-12-01", MealType.Jantar, 60m),
            Entry("2026-12-01", MealType.CafeDaManha, 90m)
        };

        // Só almoço + jantar = 120 > 100 (o café da manhã não conta nem aparece).
        List<FoodLogEntry> result = FoodLogFilter.Apply(
            all, new[] { MealType.Almoco, MealType.Jantar }, new[] { ProteinOver100 }, FilterScope.PerDay);
        Assert.Equal(2, result.Count);

        // Só almoço = 60 -> o dia não passa.
        Assert.Empty(FoodLogFilter.Apply(all, new[] { MealType.Almoco }, new[] { ProteinOver100 }, FilterScope.PerDay));
    }

    [Fact]
    public void MultipleConditions_ShouldRequireAll()
    {
        List<FoodLogEntry> all = new()
        {
            Entry("2026-12-01", MealType.Almoco, 120m, kcal: 500m),
            Entry("2026-12-01", MealType.Jantar, 120m, kcal: 900m)
        };

        NutrientCondition kcalBelow600 = new(NutrientKind.EnergyKcal, ComparisonOperator.LessThan, 600m);
        List<FoodLogEntry> result = FoodLogFilter.Apply(all, null, new[] { ProteinOver100, kcalBelow600 }, FilterScope.PerEntry);

        Assert.Single(result);
        Assert.Equal(500m, result[0].EnergyKcal);
    }

    [Theory]
    [InlineData(ComparisonOperator.GreaterThan, 10, false)]
    [InlineData(ComparisonOperator.GreaterOrEqual, 10, true)]
    [InlineData(ComparisonOperator.LessThan, 10, false)]
    [InlineData(ComparisonOperator.LessOrEqual, 10, true)]
    public void Operators_ShouldTreatBoundaryCorrectly(ComparisonOperator op, int value, bool expected)
    {
        FoodLogEntry entry = Entry("2026-12-01", MealType.Almoco, 10m);

        Assert.Equal(expected, new NutrientCondition(NutrientKind.Protein, op, value).IsMet(entry.GetNutrients()));
    }

    [Fact]
    public void EveryNutrientKind_ShouldBeReadable()
    {
        NutrientProfile profile = new(1m, 2m, 3m, 4m, 5m, 6m, 7m, 8m, 9m, 10m, 11m, 12m);

        decimal[] values = Enum.GetValues<NutrientKind>().Select(kind => profile.ValueIn(kind)).ToArray();

        Assert.Equal(new decimal[] { 1, 2, 5, 3, 4, 6, 7, 8, 9, 10, 11, 12 }, values);
    }
}

/// <summary>Handlers contra um banco SQLite em memória (mesmo estilo dos demais testes de CQRS).</summary>
public class FoodLogHandlerTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly CurrentTenantService _tenantService = new();
    private readonly DbContextOptions<GestoqueDbContext> _options;
    private readonly NutritionCatalog _catalog = new(
        new NutritionCatalogOptions { ExternalTablesPath = Path.Combine(Path.GetTempPath(), "gestoque-foodlog-none") },
        NullLogger<NutritionCatalog>.Instance);
    private readonly Guid _tenantA = Guid.NewGuid();
    private readonly Guid _tenantB = Guid.NewGuid();

    public FoodLogHandlerTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<GestoqueDbContext>().UseSqlite(_connection).Options;

        using GestoqueDbContext context = new(_options, _tenantService);
        context.Database.EnsureCreated();
        context.Tenants.Add(new Tenant { Id = _tenantA, NomeFantasia = "A", RazaoSocial = "A", Cnpj = "11.111.111/0001-11" });
        context.Tenants.Add(new Tenant { Id = _tenantB, NomeFantasia = "B", RazaoSocial = "B", Cnpj = "22.222.222/0001-22" });
        context.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    private GestoqueDbContext NewContext() => new(_options, _tenantService);

    private FoodItem Cheese() => _catalog.SearchFoods(NutritionSource.Ibge, "queijo mussarela", 1).Single();

    private async Task<Guid> AddAsync(DateOnly date, MealType meal, decimal quantity, string? measure, FoodItem? food = null)
    {
        food ??= Cheese();
        using GestoqueDbContext context = NewContext();
        return await new AddFoodLogEntryCommandHandler(context, _tenantService, _catalog)
            .Handle(new AddFoodLogEntryCommand(date, food.Source, food.Id, quantity, measure, meal), CancellationToken.None);
    }

    private async Task<FoodLogMonthDto> MonthAsync(int year, int month, List<MealType>? meals = null,
        List<NutrientCondition>? conditions = null, FilterScope scope = FilterScope.PerEntry)
    {
        using GestoqueDbContext context = NewContext();
        return await new GetFoodLogMonthQueryHandler(context, _tenantService, _catalog)
            .Handle(new GetFoodLogMonthQuery(year, month, meals, conditions, scope), CancellationToken.None);
    }

    [Fact]
    public async Task Add_ShouldPersistSnapshotWithNutrientsOfThreeSlices()
    {
        _tenantService.SetTenantId(_tenantA);
        FoodItem cheese = Cheese();

        await AddAsync(new DateOnly(2026, 12, 5), MealType.CafeDaManha, 3m, "fatia"); // 3 x 20 g = 60 g

        FoodLogMonthDto month = await MonthAsync(2026, 12);
        FoodLogEntryDto entry = Assert.Single(month.Entries);
        Assert.Equal(60m, entry.Grams);
        Assert.Equal(cheese.Name, entry.FoodName);
        Assert.Equal(Math.Round(cheese.Per100g.ProteinG * 0.6m, 2, MidpointRounding.AwayFromZero), entry.Nutrients.ProteinG);
        Assert.Equal("IBGE", entry.SourceName);
    }

    [Fact]
    public async Task Month_ShouldOnlyReturnThatMonth_AndKeepOtherMonthsSaved()
    {
        _tenantService.SetTenantId(_tenantA);
        await AddAsync(new DateOnly(2026, 11, 30), MealType.Jantar, 100m, null);
        await AddAsync(new DateOnly(2026, 12, 1), MealType.Almoco, 100m, null);
        await AddAsync(new DateOnly(2026, 12, 31), MealType.Almoco, 100m, null);
        await AddAsync(new DateOnly(2027, 1, 1), MealType.Almoco, 100m, null);

        Assert.Equal(2, (await MonthAsync(2026, 12)).Entries.Count);
        Assert.Single((await MonthAsync(2026, 11)).Entries);
        Assert.Single((await MonthAsync(2027, 1)).Entries);
        Assert.Empty((await MonthAsync(2026, 10)).Entries);
    }

    [Fact]
    public async Task Month_ShouldIsolateTenants()
    {
        _tenantService.SetTenantId(_tenantA);
        await AddAsync(new DateOnly(2026, 12, 5), MealType.Almoco, 100m, null);

        _tenantService.SetTenantId(_tenantB);
        Assert.Empty((await MonthAsync(2026, 12)).Entries);

        _tenantService.SetTenantId(_tenantA);
        Assert.Single((await MonthAsync(2026, 12)).Entries);
    }

    [Fact]
    public async Task Month_ShouldFilterByMealAndNutrient_AndReportTotals()
    {
        _tenantService.SetTenantId(_tenantA);
        // ~ 22 g de proteína por 100 g de queijo: 500 g => > 100 g de proteína.
        await AddAsync(new DateOnly(2026, 12, 2), MealType.Almoco, 500m, null);
        await AddAsync(new DateOnly(2026, 12, 3), MealType.Jantar, 100m, null);
        await AddAsync(new DateOnly(2026, 12, 4), MealType.Almoco, 100m, null);

        FoodLogMonthDto lunch = await MonthAsync(2026, 12, new List<MealType> { MealType.Almoco });
        Assert.Equal(2, lunch.MatchedEntries);
        Assert.Equal(3, lunch.TotalEntries);

        FoodLogMonthDto highProtein = await MonthAsync(
            2026, 12, null,
            new List<NutrientCondition> { new(NutrientKind.Protein, ComparisonOperator.GreaterThan, 100m) });
        Assert.Equal(1, highProtein.MatchedEntries);
        Assert.Equal(new DateOnly(2026, 12, 2), highProtein.Days.Single().Date);
        Assert.Equal(highProtein.Entries.Single().Nutrients.ProteinG, highProtein.Total.ProteinG);
    }

    [Fact]
    public async Task Month_PerDayScope_ShouldSumEntriesOfTheDay()
    {
        _tenantService.SetTenantId(_tenantA);
        // Dia 2: 3 x ~22 g = ~66 g por registro (não passa por registro), ~198 g no dia.
        await AddAsync(new DateOnly(2026, 12, 2), MealType.CafeDaManha, 300m, null);
        await AddAsync(new DateOnly(2026, 12, 2), MealType.Almoco, 300m, null);
        await AddAsync(new DateOnly(2026, 12, 2), MealType.Jantar, 300m, null);
        await AddAsync(new DateOnly(2026, 12, 3), MealType.Almoco, 100m, null);

        List<NutrientCondition> over100 = new() { new(NutrientKind.Protein, ComparisonOperator.GreaterThan, 100m) };

        Assert.Equal(0, (await MonthAsync(2026, 12, null, over100, FilterScope.PerEntry)).MatchedEntries);

        FoodLogMonthDto perDay = await MonthAsync(2026, 12, null, over100, FilterScope.PerDay);
        Assert.Equal(3, perDay.MatchedEntries);
        Assert.Equal(new DateOnly(2026, 12, 2), perDay.Days.Single().Date);
        Assert.True(perDay.Days.Single().Nutrients.ProteinG > 100m);
    }

    [Fact]
    public async Task Update_ShouldRecalculateFromTable_AndRespectTenant()
    {
        _tenantService.SetTenantId(_tenantA);
        Guid id = await AddAsync(new DateOnly(2026, 12, 5), MealType.Almoco, 1m, "fatia");

        using (GestoqueDbContext context = NewContext())
        {
            await new UpdateFoodLogEntryCommandHandler(context, _tenantService, _catalog)
                .Handle(new UpdateFoodLogEntryCommand(id, 4m), CancellationToken.None);
        }

        FoodLogEntryDto entry = Assert.Single((await MonthAsync(2026, 12)).Entries);
        Assert.Equal(4m, entry.Quantity);
        Assert.Equal(80m, entry.Grams);

        // Outra empresa não enxerga nem altera o registro.
        _tenantService.SetTenantId(_tenantB);
        using GestoqueDbContext other = NewContext();
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            new UpdateFoodLogEntryCommandHandler(other, _tenantService, _catalog)
                .Handle(new UpdateFoodLogEntryCommand(id, 1m), CancellationToken.None));
    }

    [Fact]
    public async Task Update_WhenTableWasRemoved_ShouldScaleStoredSnapshot()
    {
        _tenantService.SetTenantId(_tenantA);
        string path = Path.Combine(Path.GetTempPath(), "gestoque-foodlog-" + Guid.NewGuid().ToString("N"));
        NutritionCatalog catalog = new(new NutritionCatalogOptions { ExternalTablesPath = path }, NullLogger<NutritionCatalog>.Instance);
        catalog.Import(NutritionSource.Dietbox, System.Text.Encoding.UTF8.GetBytes("nome;kcal;proteina;lipidios;carboidrato\nQueijo X;300;20;20;5\n"));
        FoodItem food = catalog.SearchFoods(NutritionSource.Dietbox, "queijo", 1).Single();

        Guid id;
        using (GestoqueDbContext context = NewContext())
        {
            id = await new AddFoodLogEntryCommandHandler(context, _tenantService, catalog)
                .Handle(new AddFoodLogEntryCommand(new DateOnly(2026, 12, 5), NutritionSource.Dietbox, food.Id, 100m, null, MealType.Almoco), CancellationToken.None);
        }

        catalog.RemoveImported(NutritionSource.Dietbox); // o histórico não pode quebrar nem mudar

        using (GestoqueDbContext context = NewContext())
        {
            await new UpdateFoodLogEntryCommandHandler(context, _tenantService, catalog)
                .Handle(new UpdateFoodLogEntryCommand(id, 200m), CancellationToken.None);
        }

        FoodLogEntryDto entry = Assert.Single((await MonthAsync(2026, 12)).Entries);
        Assert.Equal("Queijo X", entry.FoodName);
        Assert.Equal(40m, entry.Nutrients.ProteinG);   // 20 g x 2
        Assert.Equal(600m, entry.Nutrients.EnergyKcal);

        Directory.Delete(path, recursive: true);
    }

    [Fact]
    public async Task Remove_ShouldDeleteOnlyOwnEntry()
    {
        _tenantService.SetTenantId(_tenantA);
        Guid id = await AddAsync(new DateOnly(2026, 12, 5), MealType.Almoco, 100m, null);

        _tenantService.SetTenantId(_tenantB);
        using (GestoqueDbContext other = NewContext())
        {
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                new RemoveFoodLogEntryCommandHandler(other, _tenantService).Handle(new RemoveFoodLogEntryCommand(id), CancellationToken.None));
        }

        _tenantService.SetTenantId(_tenantA);
        using (GestoqueDbContext own = NewContext())
        {
            await new RemoveFoodLogEntryCommandHandler(own, _tenantService).Handle(new RemoveFoodLogEntryCommand(id), CancellationToken.None);
        }

        Assert.Empty((await MonthAsync(2026, 12)).Entries);
    }

    [Fact]
    public async Task Handlers_WithoutTenant_ShouldThrow()
    {
        CurrentTenantService noTenant = new();
        using GestoqueDbContext context = new(_options, noTenant);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new GetFoodLogMonthQueryHandler(context, noTenant, _catalog)
                .Handle(new GetFoodLogMonthQuery(2026, 12), CancellationToken.None));
    }

    [Theory]
    [InlineData(1999, 12)]
    [InlineData(2026, 0)]
    [InlineData(2026, 13)]
    public async Task Month_WithInvalidPeriod_ShouldThrow(int year, int month)
    {
        _tenantService.SetTenantId(_tenantA);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => MonthAsync(year, month));
    }

    [Fact]
    public async Task Add_WithUnknownFoodOrBadQuantity_ShouldThrow()
    {
        _tenantService.SetTenantId(_tenantA);
        using GestoqueDbContext context = NewContext();
        AddFoodLogEntryCommandHandler handler = new(context, _tenantService, _catalog);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => handler.Handle(
            new AddFoodLogEntryCommand(new DateOnly(2026, 12, 5), NutritionSource.Taco, "taco-99999", 1m, null, MealType.Almoco), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => handler.Handle(
            new AddFoodLogEntryCommand(new DateOnly(2026, 12, 5), NutritionSource.Taco, "taco-1", 0m, null, MealType.Almoco), CancellationToken.None));
    }
}

using Gestoque.Application.Common.Interfaces;
using Gestoque.Domain.Nutrition;
using MediatR;

namespace Gestoque.Application.Features.Nutrition;

// ---------------------------------------------------------------------------------------------
// As tabelas nutricionais são dados de referência globais: nenhuma query exige empresa (tenant).
// ---------------------------------------------------------------------------------------------

public record GetNutritionTablesQuery : IRequest<List<NutritionTableDto>>;

public class GetNutritionTablesQueryHandler : IRequestHandler<GetNutritionTablesQuery, List<NutritionTableDto>>
{
    private readonly INutritionCatalog _catalog;

    public GetNutritionTablesQueryHandler(INutritionCatalog catalog)
    {
        _catalog = catalog;
    }

    public Task<List<NutritionTableDto>> Handle(GetNutritionTablesQuery request, CancellationToken cancellationToken)
    {
        List<NutritionTableDto> tables = _catalog.GetTables()
            .Select(table => new NutritionTableDto(
                table.Source,
                table.Name,
                table.FullName,
                table.Description,
                table.IsAvailable,
                table.FoodCount,
                table.Notice,
                table.IsBundled))
            .ToList();

        return Task.FromResult(tables);
    }
}

public record ImportNutritionTableCommand(NutritionSource Source, byte[] Content) : IRequest<NutritionImportResultDto>;

public class ImportNutritionTableCommandHandler : IRequestHandler<ImportNutritionTableCommand, NutritionImportResultDto>
{
    private readonly INutritionCatalog _catalog;

    public ImportNutritionTableCommandHandler(INutritionCatalog catalog)
    {
        _catalog = catalog;
    }

    public Task<NutritionImportResultDto> Handle(ImportNutritionTableCommand request, CancellationToken cancellationToken)
    {
        NutritionImportResult result = _catalog.Import(request.Source, request.Content);

        return Task.FromResult(new NutritionImportResultDto(
            result.Succeeded,
            result.TotalRows,
            result.ImportedFoods,
            result.FoodsWithMeasures,
            result.SkippedCount,
            result.WarningCount,
            result.Skipped.Select(issue => new NutritionImportIssueDto(issue.Line, issue.Message)).ToList(),
            result.Warnings.Select(issue => new NutritionImportIssueDto(issue.Line, issue.Message)).ToList(),
            result.Error));
    }
}

public record RemoveNutritionTableCommand(NutritionSource Source) : IRequest;

public class RemoveNutritionTableCommandHandler : IRequestHandler<RemoveNutritionTableCommand>
{
    private readonly INutritionCatalog _catalog;

    public RemoveNutritionTableCommandHandler(INutritionCatalog catalog)
    {
        _catalog = catalog;
    }

    public Task Handle(RemoveNutritionTableCommand request, CancellationToken cancellationToken)
    {
        _catalog.RemoveImported(request.Source);
        return Task.CompletedTask;
    }
}

public record SearchFoodsQuery(NutritionSource Source, string? Term, int Take = 30) : IRequest<List<FoodSummaryDto>>;

public class SearchFoodsQueryHandler : IRequestHandler<SearchFoodsQuery, List<FoodSummaryDto>>
{
    private readonly INutritionCatalog _catalog;

    public SearchFoodsQueryHandler(INutritionCatalog catalog)
    {
        _catalog = catalog;
    }

    public Task<List<FoodSummaryDto>> Handle(SearchFoodsQuery request, CancellationToken cancellationToken)
    {
        List<FoodSummaryDto> foods = _catalog.SearchFoods(request.Source, request.Term, request.Take)
            .Select(NutritionMapper.ToSummary)
            .ToList();

        return Task.FromResult(foods);
    }
}

public record CalculateNutritionQuery(NutritionSource Source, List<MealEntryInput> Entries)
    : IRequest<NutritionResultDto>;

public class CalculateNutritionQueryHandler : IRequestHandler<CalculateNutritionQuery, NutritionResultDto>
{
    private const int DisplayDecimals = 2;

    private readonly INutritionCatalog _catalog;

    public CalculateNutritionQueryHandler(INutritionCatalog catalog)
    {
        _catalog = catalog;
    }

    public Task<NutritionResultDto> Handle(CalculateNutritionQuery request, CancellationToken cancellationToken)
    {
        NutritionTableInfo table = _catalog.GetTables().First(item => item.Source == request.Source);

        List<(MealEntryInput Input, FoodItem Food, decimal Grams, NutrientProfile Nutrients)> calculated = new();
        List<string> warnings = new();

        foreach (MealEntryInput entry in request.Entries)
        {
            FoodItem food = _catalog.FindFood(request.Source, entry.FoodId)
                ?? throw new KeyNotFoundException(
                    $"Alimento '{entry.FoodId}' não encontrado na tabela {table.Name}.");

            // Regras de conversão (medida caseira -> gramas) e proporção por 100 g ficam no Domain.
            decimal grams = food.ResolveGrams(entry.Quantity, entry.MeasureName);
            NutrientProfile nutrients = food.ForGrams(grams);

            calculated.Add((entry, food, grams, nutrients));

            if (!food.HasMacronutrientData)
            {
                warnings.Add(
                    $"'{food.Name}' não possui dados de macronutrientes na tabela {table.Name}; " +
                    "os totais estão subestimados.");
            }
        }

        // Os totais somam valores exatos; o arredondamento ocorre apenas na apresentação.
        NutrientProfile total = NutrientProfile.Sum(calculated.Select(item => item.Nutrients));

        List<MealSubtotalDto> meals = calculated
            .GroupBy(item => item.Input.Meal)
            .OrderBy(group => group.Key)
            .Select(group => new MealSubtotalDto(
                group.Key,
                NutritionMapper.ToTotals(NutrientProfile.Sum(group.Select(item => item.Nutrients)), DisplayDecimals)))
            .ToList();

        List<MealEntryResultDto> entries = calculated
            .Select(item => new MealEntryResultDto(
                item.Food.Id,
                item.Food.Name,
                item.Input.Meal,
                item.Input.Quantity,
                string.IsNullOrWhiteSpace(item.Input.MeasureName) ? null : item.Input.MeasureName,
                Math.Round(item.Grams, DisplayDecimals, MidpointRounding.AwayFromZero),
                item.Food.HasMacronutrientData,
                NutritionMapper.ToTotals(item.Nutrients, DisplayDecimals)))
            .ToList();

        (decimal protein, decimal carbohydrate, decimal fat) = total.MacroEnergyDistribution();

        NutritionResultDto result = new(
            request.Source,
            table.Name,
            entries,
            meals,
            NutritionMapper.ToTotals(total, DisplayDecimals),
            new MacroDistributionDto(
                Math.Round(protein, 1, MidpointRounding.AwayFromZero),
                Math.Round(carbohydrate, 1, MidpointRounding.AwayFromZero),
                Math.Round(fat, 1, MidpointRounding.AwayFromZero)),
            warnings.Distinct().ToList());

        return Task.FromResult(result);
    }
}

internal static class NutritionMapper
{
    public static FoodSummaryDto ToSummary(FoodItem food)
    {
        return new FoodSummaryDto(
            food.Id,
            food.Name,
            food.Category,
            food.HasMacronutrientData,
            food.Per100g.EnergyKcal,
            food.Measures.Select(measure => new HouseholdMeasureDto(measure.Name, measure.Grams)).ToList());
    }

    public static NutrientTotalsDto ToTotals(NutrientProfile profile, int decimals)
    {
        NutrientProfile rounded = profile.Round(decimals);

        return new NutrientTotalsDto(
            rounded.EnergyKcal,
            rounded.ProteinG,
            rounded.FatG,
            rounded.SaturatedFatG,
            rounded.CarbohydrateG,
            rounded.FiberG,
            rounded.SodiumMg,
            rounded.CholesterolMg,
            rounded.CalciumMg,
            rounded.IronMg,
            rounded.PotassiumMg,
            rounded.VitaminCMg);
    }
}


using Gestoque.Domain.Nutrition;

namespace Gestoque.Application.Features.Nutrition;

public record NutritionTableDto(
    NutritionSource Source,
    string Name,
    string FullName,
    string Description,
    bool IsAvailable,
    int FoodCount,
    string? Notice,
    bool IsBundled)
{
    /// <summary>Tabelas que não acompanham o sistema aceitam importação de CSV.</summary>
    public bool CanImport => !IsBundled;
}

public record HouseholdMeasureDto(string Name, decimal Grams);

public record FoodSummaryDto(
    string Id,
    string Name,
    string Category,
    bool HasMacronutrientData,
    decimal EnergyKcalPer100g,
    List<HouseholdMeasureDto> Measures);

/// <summary>
/// Alimento consumido. Sem <see cref="MeasureName"/>, <see cref="Quantity"/> é em gramas;
/// com medida caseira, é o número de medidas (ex.: 3 "fatia").
/// </summary>
public record MealEntryInput(
    string FoodId,
    decimal Quantity,
    string? MeasureName,
    MealType Meal);

public record NutrientTotalsDto(
    decimal EnergyKcal,
    decimal ProteinG,
    decimal FatG,
    decimal SaturatedFatG,
    decimal CarbohydrateG,
    decimal FiberG,
    decimal SodiumMg,
    decimal CholesterolMg,
    decimal CalciumMg,
    decimal IronMg,
    decimal PotassiumMg,
    decimal VitaminCMg);

public record MacroDistributionDto(
    decimal ProteinPercent,
    decimal CarbohydratePercent,
    decimal FatPercent);

public record MealEntryResultDto(
    string FoodId,
    string FoodName,
    MealType Meal,
    decimal Quantity,
    string? MeasureName,
    decimal Grams,
    bool HasMacronutrientData,
    NutrientTotalsDto Nutrients);

public record MealSubtotalDto(MealType Meal, NutrientTotalsDto Nutrients);

public record NutritionResultDto(
    NutritionSource Source,
    string SourceName,
    List<MealEntryResultDto> Entries,
    List<MealSubtotalDto> Meals,
    NutrientTotalsDto Total,
    MacroDistributionDto Macros,
    List<string> Warnings);

public record NutritionImportIssueDto(int Line, string Message);

public record NutritionImportResultDto(
    bool Succeeded,
    int TotalRows,
    int ImportedFoods,
    int FoodsWithMeasures,
    int SkippedCount,
    int WarningCount,
    List<NutritionImportIssueDto> Skipped,
    List<NutritionImportIssueDto> Warnings,
    string? Error);

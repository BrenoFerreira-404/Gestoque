using Gestoque.Domain.Nutrition;

namespace Gestoque.Application.Features.Nutrition;

public record FoodLogEntryDto(
    Guid Id,
    DateOnly Date,
    MealType Meal,
    NutritionSource Source,
    string SourceName,
    string FoodId,
    string FoodName,
    decimal Quantity,
    string? MeasureName,
    decimal Grams,
    bool HasMacronutrientData,
    NutrientTotalsDto Nutrients);

/// <summary>Totais de um dia (considerando apenas os registros que passaram pelos filtros).</summary>
public record FoodLogDayDto(
    DateOnly Date,
    int EntryCount,
    NutrientTotalsDto Nutrients,
    MacroDistributionDto Macros);

/// <summary>Visão de um mês do diário alimentar, já filtrada.</summary>
/// <param name="MatchedEntries">Registros que passaram pelos filtros (= Entries.Count).</param>
/// <param name="TotalEntries">Registros do mês sem nenhum filtro.</param>
public record FoodLogMonthDto(
    int Year,
    int Month,
    List<FoodLogEntryDto> Entries,
    List<FoodLogDayDto> Days,
    NutrientTotalsDto Total,
    MacroDistributionDto Macros,
    int MatchedEntries,
    int TotalEntries,
    List<string> Warnings);

using Gestoque.Application.Common.Interfaces;
using Gestoque.Domain.Nutrition;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Gestoque.Application.Features.Nutrition;

// ---------------------------------------------------------------------------------------------
// Diário alimentar: os registros pertencem à empresa ativa (tenant). Todo handler exige tenant.
// ---------------------------------------------------------------------------------------------

internal static class FoodLogRules
{
    public const int MinYear = 2000;
    public const int MaxYear = 2100;
    public const int StoredDecimals = 2;

    public static Guid RequireTenant(ICurrentTenantService currentTenant)
    {
        return currentTenant.TenantId
            ?? throw new InvalidOperationException("Nenhuma empresa ativa selecionada.");
    }

    public static void ValidateDate(DateOnly date)
    {
        if (date.Year < MinYear || date.Year > MaxYear)
            throw new ArgumentOutOfRangeException(nameof(date), $"A data deve estar entre {MinYear} e {MaxYear}.");
    }

    public static NutrientProfile RoundForStorage(NutrientProfile profile) => profile.Round(StoredDecimals);

    public static decimal RoundForStorage(decimal value) =>
        Math.Round(value, StoredDecimals, MidpointRounding.AwayFromZero);
}

public record AddFoodLogEntryCommand(
    DateOnly Date,
    NutritionSource Source,
    string FoodId,
    decimal Quantity,
    string? MeasureName,
    MealType Meal) : IRequest<Guid>;

public class AddFoodLogEntryCommandHandler : IRequestHandler<AddFoodLogEntryCommand, Guid>
{
    private readonly IGestoqueDbContext _context;
    private readonly ICurrentTenantService _currentTenant;
    private readonly INutritionCatalog _catalog;

    public AddFoodLogEntryCommandHandler(
        IGestoqueDbContext context,
        ICurrentTenantService currentTenant,
        INutritionCatalog catalog)
    {
        _context = context;
        _currentTenant = currentTenant;
        _catalog = catalog;
    }

    public async Task<Guid> Handle(AddFoodLogEntryCommand request, CancellationToken cancellationToken)
    {
        Guid tenantId = FoodLogRules.RequireTenant(_currentTenant);
        FoodLogRules.ValidateDate(request.Date);

        FoodItem food = _catalog.FindFood(request.Source, request.FoodId)
            ?? throw new KeyNotFoundException($"Alimento '{request.FoodId}' não encontrado na tabela selecionada.");

        // Conversão medida -> gramas e proporção por 100 g ficam no Domain.
        decimal grams = food.ResolveGrams(request.Quantity, request.MeasureName);

        FoodLogEntry entry = new()
        {
            TenantId = tenantId,
            Date = request.Date,
            Meal = request.Meal,
            Source = request.Source,
            FoodId = food.Id,
            FoodName = food.Name,
            Quantity = request.Quantity,
            MeasureName = string.IsNullOrWhiteSpace(request.MeasureName) ? null : request.MeasureName,
            Grams = FoodLogRules.RoundForStorage(grams),
            HasMacronutrientData = food.HasMacronutrientData
        };
        entry.SetNutrients(FoodLogRules.RoundForStorage(food.ForGrams(grams)));

        _context.FoodLogEntries.Add(entry);
        await _context.SaveChangesAsync(cancellationToken);

        return entry.Id;
    }
}

public record UpdateFoodLogEntryCommand(Guid EntryId, decimal Quantity) : IRequest;

public class UpdateFoodLogEntryCommandHandler : IRequestHandler<UpdateFoodLogEntryCommand>
{
    private readonly IGestoqueDbContext _context;
    private readonly ICurrentTenantService _currentTenant;
    private readonly INutritionCatalog _catalog;

    public UpdateFoodLogEntryCommandHandler(
        IGestoqueDbContext context,
        ICurrentTenantService currentTenant,
        INutritionCatalog catalog)
    {
        _context = context;
        _currentTenant = currentTenant;
        _catalog = catalog;
    }

    public async Task Handle(UpdateFoodLogEntryCommand request, CancellationToken cancellationToken)
    {
        Guid tenantId = FoodLogRules.RequireTenant(_currentTenant);

        if (request.Quantity <= 0m)
            throw new ArgumentOutOfRangeException(nameof(request), "A quantidade deve ser maior que zero.");

        FoodLogEntry entry = await _context.FoodLogEntries
            .FirstOrDefaultAsync(item => item.Id == request.EntryId && item.TenantId == tenantId, cancellationToken)
            ?? throw new KeyNotFoundException("Registro do diário não encontrado.");

        FoodItem? food = _catalog.FindFood(entry.Source, entry.FoodId);
        bool measureStillExists = string.IsNullOrWhiteSpace(entry.MeasureName)
            || food?.Measures.Any(measure => string.Equals(measure.Name, entry.MeasureName, StringComparison.OrdinalIgnoreCase)) == true;

        if (food is not null && measureStillExists)
        {
            // Caminho normal: recalcula a partir da tabela (sem acumular erro de arredondamento).
            decimal grams = food.ResolveGrams(request.Quantity, entry.MeasureName);
            entry.Grams = FoodLogRules.RoundForStorage(grams);
            entry.SetNutrients(FoodLogRules.RoundForStorage(food.ForGrams(grams)));
            entry.HasMacronutrientData = food.HasMacronutrientData;
        }
        else
        {
            // A tabela foi substituída/removida: escala o retrato salvo proporcionalmente.
            decimal factor = request.Quantity / entry.Quantity;
            entry.Grams = FoodLogRules.RoundForStorage(entry.Grams * factor);
            entry.SetNutrients(FoodLogRules.RoundForStorage(entry.GetNutrients().Scale(factor)));
        }

        entry.Quantity = request.Quantity;
        await _context.SaveChangesAsync(cancellationToken);
    }
}

public record RemoveFoodLogEntryCommand(Guid EntryId) : IRequest;

public class RemoveFoodLogEntryCommandHandler : IRequestHandler<RemoveFoodLogEntryCommand>
{
    private readonly IGestoqueDbContext _context;
    private readonly ICurrentTenantService _currentTenant;

    public RemoveFoodLogEntryCommandHandler(IGestoqueDbContext context, ICurrentTenantService currentTenant)
    {
        _context = context;
        _currentTenant = currentTenant;
    }

    public async Task Handle(RemoveFoodLogEntryCommand request, CancellationToken cancellationToken)
    {
        Guid tenantId = FoodLogRules.RequireTenant(_currentTenant);

        FoodLogEntry entry = await _context.FoodLogEntries
            .FirstOrDefaultAsync(item => item.Id == request.EntryId && item.TenantId == tenantId, cancellationToken)
            ?? throw new KeyNotFoundException("Registro do diário não encontrado.");

        _context.FoodLogEntries.Remove(entry);
        await _context.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>
/// Um mês do diário com filtros. Meses são independentes: cada mês começa vazio e o histórico dos anteriores
/// permanece salvo e consultável.
/// </summary>
/// <param name="Meals">Refeições incluídas (vazio = todas).</param>
/// <param name="Conditions">Condições de nutrientes (todas devem valer).</param>
/// <param name="Scope">Condições valem por registro ou pela soma do dia.</param>
public record GetFoodLogMonthQuery(
    int Year,
    int Month,
    List<MealType>? Meals = null,
    List<NutrientCondition>? Conditions = null,
    FilterScope Scope = FilterScope.PerEntry) : IRequest<FoodLogMonthDto>;

public class GetFoodLogMonthQueryHandler : IRequestHandler<GetFoodLogMonthQuery, FoodLogMonthDto>
{
    private const int DisplayDecimals = 2;

    private readonly IGestoqueDbContext _context;
    private readonly ICurrentTenantService _currentTenant;
    private readonly INutritionCatalog _catalog;

    public GetFoodLogMonthQueryHandler(
        IGestoqueDbContext context,
        ICurrentTenantService currentTenant,
        INutritionCatalog catalog)
    {
        _context = context;
        _currentTenant = currentTenant;
        _catalog = catalog;
    }

    public async Task<FoodLogMonthDto> Handle(GetFoodLogMonthQuery request, CancellationToken cancellationToken)
    {
        Guid tenantId = FoodLogRules.RequireTenant(_currentTenant);

        if (request.Year < FoodLogRules.MinYear || request.Year > FoodLogRules.MaxYear)
            throw new ArgumentOutOfRangeException(nameof(request), "Ano fora do intervalo permitido.");
        if (request.Month is < 1 or > 12)
            throw new ArgumentOutOfRangeException(nameof(request), "O mês deve estar entre 1 e 12.");

        DateOnly firstDay = new(request.Year, request.Month, 1);
        DateOnly firstDayNextMonth = firstDay.AddMonths(1);

        // Um mês tem poucas centenas de registros: carrega o mês e aplica as regras de filtro do Domain em memória.
        List<FoodLogEntry> monthEntries = await _context.FoodLogEntries
            .AsNoTracking()
            .Where(entry => entry.TenantId == tenantId && entry.Date >= firstDay && entry.Date < firstDayNextMonth)
            .OrderBy(entry => entry.Date)
            .ThenBy(entry => entry.Meal)
            .ThenBy(entry => entry.CreatedAt)
            .ToListAsync(cancellationToken);

        List<FoodLogEntry> matched = FoodLogFilter.Apply(
            monthEntries,
            request.Meals,
            request.Conditions,
            request.Scope);

        Dictionary<NutritionSource, string> sourceNames = _catalog.GetTables()
            .ToDictionary(table => table.Source, table => table.Name);

        List<FoodLogEntryDto> entries = matched
            .Select(entry => new FoodLogEntryDto(
                entry.Id,
                entry.Date,
                entry.Meal,
                entry.Source,
                sourceNames.GetValueOrDefault(entry.Source, entry.Source.ToString()),
                entry.FoodId,
                entry.FoodName,
                entry.Quantity,
                entry.MeasureName,
                entry.Grams,
                entry.HasMacronutrientData,
                NutritionMapper.ToTotals(entry.GetNutrients(), DisplayDecimals)))
            .ToList();

        List<FoodLogDayDto> days = matched
            .GroupBy(entry => entry.Date)
            .OrderBy(group => group.Key)
            .Select(group => BuildDay(group.Key, group.ToList()))
            .ToList();

        NutrientProfile total = NutrientProfile.Sum(matched.Select(entry => entry.GetNutrients()));

        int withoutMacros = matched.Count(entry => !entry.HasMacronutrientData);
        List<string> warnings = new();
        if (withoutMacros > 0)
        {
            warnings.Add(
                $"{withoutMacros} registro(s) são de alimentos sem dados de macronutrientes na tabela de origem; " +
                "os totais estão subestimados.");
        }

        return new FoodLogMonthDto(
            request.Year,
            request.Month,
            entries,
            days,
            NutritionMapper.ToTotals(total, DisplayDecimals),
            ToMacros(total),
            matched.Count,
            monthEntries.Count,
            warnings);
    }

    private static FoodLogDayDto BuildDay(DateOnly date, List<FoodLogEntry> dayEntries)
    {
        NutrientProfile total = NutrientProfile.Sum(dayEntries.Select(entry => entry.GetNutrients()));
        return new FoodLogDayDto(date, dayEntries.Count, NutritionMapper.ToTotals(total, DisplayDecimals), ToMacros(total));
    }

    private static MacroDistributionDto ToMacros(NutrientProfile total)
    {
        (decimal protein, decimal carbohydrate, decimal fat) = total.MacroEnergyDistribution();

        return new MacroDistributionDto(
            Math.Round(protein, 1, MidpointRounding.AwayFromZero),
            Math.Round(carbohydrate, 1, MidpointRounding.AwayFromZero),
            Math.Round(fat, 1, MidpointRounding.AwayFromZero));
    }
}

using Gestoque.Domain.Nutrition;

namespace Gestoque.Application.Common.Interfaces;

/// <summary>
/// Descrição de uma tabela de composição de alimentos e do estado de sua carga.
/// </summary>
/// <param name="Source">Tabela de origem.</param>
/// <param name="Name">Nome curto exibido no seletor (ex.: "TACO").</param>
/// <param name="FullName">Nome completo da publicação.</param>
/// <param name="Description">Resumo do conteúdo.</param>
/// <param name="FoodCount">Quantidade de alimentos carregados (0 = tabela indisponível).</param>
/// <param name="Notice">Aviso ao usuário (ex.: como carregar uma tabela que não acompanha o sistema).</param>`n/// <param name="IsBundled">Tabela que acompanha o sistema (não aceita importação).</param>
public sealed record NutritionTableInfo(
    NutritionSource Source,
    string Name,
    string FullName,
    string Description,
    int FoodCount,
    string? Notice,
    bool IsBundled)
{
    public bool IsAvailable => FoodCount > 0;

    /// <summary>Tabelas que não acompanham o sistema aceitam importação de CSV.</summary>
    public bool CanImport => !IsBundled;
}

public sealed record NutritionImportIssue(int Line, string Message);

/// <summary>Relatório da validação/importação de um CSV.</summary>
public sealed record NutritionImportResult(
    int TotalRows,
    int ImportedFoods,
    int FoodsWithMeasures,
    int SkippedCount,
    int WarningCount,
    IReadOnlyList<NutritionImportIssue> Skipped,
    IReadOnlyList<NutritionImportIssue> Warnings,
    string? Error)
{
    public bool Succeeded => Error is null && ImportedFoods > 0;
}

/// <summary>
/// Catálogo das tabelas de composição de alimentos (TACO e IBGE embutidas; as demais por importação de CSV).
/// Os dados de referência são globais (não pertencem a nenhuma empresa) e ficam em memória,
/// por isso a API é síncrona.
/// </summary>
public interface INutritionCatalog
{
    IReadOnlyList<NutritionTableInfo> GetTables();

    /// <summary>
    /// Busca alimentos por nome (sem diferenciar acentos/maiúsculas; todos os termos devem casar).
    /// </summary>
    IReadOnlyList<FoodItem> SearchFoods(NutritionSource source, string? term, int take);

    FoodItem? FindFood(NutritionSource source, string foodId);

    /// <summary>
    /// Valida e importa um CSV para uma tabela que não acompanha o sistema, substituindo a anterior.
    /// Nada é gravado quando o arquivo é inválido (a tabela atual permanece).
    /// </summary>
    NutritionImportResult Import(NutritionSource source, byte[] csvContent);

    /// <summary>Remove a tabela importada (volta a ficar indisponível).</summary>
    void RemoveImported(NutritionSource source);
}



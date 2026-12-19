using Gestoque.Domain.Nutrition;

namespace Gestoque.Infrastructure.Nutrition;

internal sealed record NutritionSourceDescriptor(
    NutritionSource Source,
    string Name,
    string FullName,
    string Description,
    string FileCode,
    string LicenseReason,
    string? LoadedNotice,
    bool IsBundled = false)
{
    public string FileName => $"{FileCode}.csv";
}

/// <summary>
/// Metadados estáticos das cinco tabelas suportadas.
/// </summary>
internal static class NutritionSourceCatalog
{
    public static readonly IReadOnlyList<NutritionSourceDescriptor> All = new[]
    {
        new NutritionSourceDescriptor(
            NutritionSource.Taco,
            "TACO",
            "Tabela Brasileira de Composição de Alimentos (TACO) - 4ª edição ampliada e revisada, NEPA/UNICAMP",
            "597 alimentos brasileiros, valores por 100 g de parte comestível.",
            "taco",
            "incluída no sistema",
            "Alimentos com valor em análise na TACO (ex.: leite integral) aparecem sem dados de macronutrientes.",
            IsBundled: true),

        new NutritionSourceDescriptor(
            NutritionSource.Ibge,
            "IBGE",
            "Tabela de Composição Nutricional dos Alimentos Consumidos no Brasil e Tabela de Medidas Referidas (POF 2008-2009), IBGE",
            "1.971 alimentos e preparações da Pesquisa de Orçamentos Familiares, com medidas caseiras oficiais.",
            "ibge",
            "incluída no sistema",
            "Fonte: IBGE, Pesquisa de Orçamentos Familiares 2008-2009 (dados públicos). Cada linha é um alimento + preparação, por 100 g.",
            IsBundled: true),

        new NutritionSourceDescriptor(
            NutritionSource.SoniaTucunduva,
            "Sônia Tucunduva",
            "Avaliação Nutricional de Refeições - Tabela de Medidas Caseiras, Sônia Tucunduva Philippi",
            "Alimentos em medidas caseiras (fatia, colher, xícara), usada na prática clínica.",
            "sonia-tucunduva",
            "obra protegida por direitos autorais",
            null),

        new NutritionSourceDescriptor(
            NutritionSource.Dietbox,
            "Dietbox",
            "Base de alimentos do software Dietbox",
            "Base proprietária de alimentos e medidas caseiras do Dietbox.",
            "dietbox",
            "base proprietária",
            null),

        new NutritionSourceDescriptor(
            NutritionSource.Tbca,
            "TBCA",
            "Tabela Brasileira de Composição de Alimentos (TBCA), USP / Food Research Center",
            "Tabela da USP com ampla cobertura de alimentos e nutrientes.",
            "tbca",
            "licença CC BY-NC-ND, que proíbe redistribuição derivada",
            null),
    };
}


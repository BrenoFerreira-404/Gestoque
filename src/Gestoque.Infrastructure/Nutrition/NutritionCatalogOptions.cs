namespace Gestoque.Infrastructure.Nutrition;

/// <summary>
/// Configuração do catálogo nutricional (seção "Nutrition" do appsettings).
/// </summary>
public sealed class NutritionCatalogOptions
{
    /// <summary>
    /// Pasta com as tabelas que não acompanham o sistema (um CSV por tabela: ibge.csv,
    /// sonia-tucunduva.csv, dietbox.csv, tbca.csv). Quando vazio, usa
    /// <c>App_Data/nutrition-tables</c> ao lado da aplicação.
    /// </summary>
    public string? ExternalTablesPath { get; set; }

    public string ResolveExternalTablesPath()
    {
        return string.IsNullOrWhiteSpace(ExternalTablesPath)
            ? Path.Combine(AppContext.BaseDirectory, "App_Data", "nutrition-tables")
            : ExternalTablesPath;
    }
}

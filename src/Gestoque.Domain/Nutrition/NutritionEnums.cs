namespace Gestoque.Domain.Nutrition;

/// <summary>
/// Tabelas de composição de alimentos suportadas pela calculadora nutricional.
/// </summary>
public enum NutritionSource
{
    Taco = 1,
    Ibge = 2,
    SoniaTucunduva = 3,
    Dietbox = 4,
    Tbca = 5
}

/// <summary>
/// Refeições do dia usadas para agrupar os alimentos consumidos.
/// </summary>
public enum MealType
{
    CafeDaManha = 1,
    LancheDaManha = 2,
    Almoco = 3,
    LancheDaTarde = 4,
    Jantar = 5,
    Ceia = 6
}

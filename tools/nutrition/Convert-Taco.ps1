<#
.SYNOPSIS
    Converte o JSON publico da TACO (4a edicao) para o formato compacto embutido no Gestoque.

.DESCRIPTION
    Le o arquivo TACO.json (um array com 597 alimentos, valores por 100 g) e gera
    src/Gestoque.Infrastructure/Nutrition/Data/taco.json contendo apenas os nutrientes usados
    pela calculadora nutricional. Valores nao numericos ("NA" = nao analisado, "Tr" = traco,
    "*" = em analise, vazio) sao gravados como 0; negativos residuais (ruido analitico) viram 0.
    Alimentos sem nenhum dado de macronutriente (ex.: leite integral, marcado com "*" na TACO 4a ed.)
    recebem hasMacros=false para que a calculadora avise o usuario em vez de somar zeros silenciosamente.

    Fonte original: NEPA/UNICAMP - Tabela Brasileira de Composicao de Alimentos (TACO), 4a ed.
    Transcricao JSON: https://github.com/marcelosanto/tabela_taco (licenca MIT)

.EXAMPLE
    ./tools/nutrition/Convert-Taco.ps1 -InputPath ./TACO.json
#>
param(
    [Parameter(Mandatory = $true)]
    [string] $InputPath,

    [string] $OutputPath
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrEmpty($OutputPath)) {
    $scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
    $OutputPath = Join-Path $scriptDir '..\..\src\Gestoque.Infrastructure\Nutrition\Data\taco.json'
}

function ConvertTo-Nutrient($value, [int] $digits = 2) {
    if ($value -is [double] -or $value -is [int] -or $value -is [decimal]) {
        return [math]::Max([double] 0, [math]::Round([double] $value, $digits))
    }
    return 0
}

function Test-Numeric($value) {
    return ($value -is [double] -or $value -is [int] -or $value -is [decimal] -or $value -is [long])
}

$raw = Get-Content -LiteralPath $InputPath -Raw -Encoding UTF8 | ConvertFrom-Json

$foods = foreach ($item in $raw) {
    [ordered]@{
        id          = [int] $item.id
        name        = $item.description.Trim()
        category    = $item.category.Trim()
        hasMacros   = ((Test-Numeric $item.energy_kcal) -or (Test-Numeric $item.protein_g) -or (Test-Numeric $item.lipid_g) -or (Test-Numeric $item.carbohydrate_g))
        kcal        = ConvertTo-Nutrient $item.energy_kcal 1
        protein     = ConvertTo-Nutrient $item.protein_g
        fat         = ConvertTo-Nutrient $item.lipid_g
        satFat      = ConvertTo-Nutrient $item.saturated_g
        carb        = ConvertTo-Nutrient $item.carbohydrate_g
        fiber       = ConvertTo-Nutrient $item.fiber_g
        sodium      = ConvertTo-Nutrient $item.sodium_mg
        cholesterol = ConvertTo-Nutrient $item.cholesterol_mg
        calcium     = ConvertTo-Nutrient $item.calcium_mg
        iron        = ConvertTo-Nutrient $item.iron_mg
        potassium   = ConvertTo-Nutrient $item.potassium_mg
        vitaminC    = ConvertTo-Nutrient $item.vitaminC_mg
    }
}

$document = [ordered]@{
    source  = 'TACO'
    edition = 'Tabela Brasileira de Composicao de Alimentos - 4a edicao ampliada e revisada (NEPA/UNICAMP, 2011)'
    basis   = 'Valores por 100 g de parte comestivel'
    foods   = @($foods)
}

$json = $document | ConvertTo-Json -Depth 4 -Compress
$OutputPath = [System.IO.Path]::GetFullPath($OutputPath)
New-Item -ItemType Directory -Force -Path (Split-Path $OutputPath -Parent) | Out-Null
[System.IO.File]::WriteAllText($OutputPath, $json, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "Gerado: $OutputPath ($($foods.Count) alimentos)"




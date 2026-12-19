---
tags:
  - projeto
  - ui
  - dominio
updated: '2026-12-19'
---
# Calculadora Nutricional

> Pagina `/nutricao` (menu "Calculadora Nutricional"). O usuario escolhe a tabela, adiciona o que comeu e o app soma os nutrientes. Exemplo: 3 fatias de queijo x 5 g de carboidrato por fatia = 15 g.

## Fluxo

1. Escolher a tabela de busca: TACO, IBGE, Sonia Tucunduva, Dietbox ou TBCA (as tres ultimas exigem importar um CSV pela propria tela).
2. Registrar: data (nao aceita futuro), refeicao, alimento, quantidade e medida caseira ou gramas. O registro e **salvo no banco** na hora.
3. Diario do mes: calendario com kcal/proteina por dia; clicar no dia mostra so ele. Cada mes e independente (o mes novo comeca vazio; os anteriores continuam salvos e sao navegaveis com as setas). Totais (kcal, proteina, carboidrato, gordura, fibra, sodio + saturada, colesterol, calcio, ferro, potassio, vitamina C), distribuicao calorica dos macros (4/4/9) e subtotal por refeicao.
4. Filtros (botao "Aplicar filtros"): refeicoes (varias, vazio = todas) e condicoes de nutriente (ex.: proteina maior que 100 g; todas devem valer), avaliadas **em cada alimento** ou **no total do dia** (o dia passa se a soma das refeicoes filtradas atende; mostra todos os alimentos do dia).

## Persistencia

- Entidade `FoodLogEntry` (tabela `FoodLogEntries`, migration `AddFoodLogEntries`): por empresa (tenant, com query filter) + indice `(TenantId, Date)`. Guarda **snapshot** dos nutrientes (2 casas) e da tabela de origem, entao trocar/remover uma tabela importada nao altera o historico.
- Editar a quantidade recalcula pela tabela; se a tabela nao existir mais, escala o snapshot proporcionalmente.
- Datas sao `DateOnly` e o "hoje" e calculado no fuso de Brasilia (o Docker roda em UTC).
- Regras de filtro puras em `Domain/Nutrition/FoodLogFilter.cs`; consulta `GetFoodLogMonthQuery` carrega o mes do tenant e aplica o filtro em memoria.
## Camadas

- Domain (`Gestoque.Domain/Nutrition`): `NutrientProfile` (soma/escala/arredondamento), `FoodItem` (`ResolveGrams` medida -> gramas, `ForGrams`), `NutritionSource`, `MealType`.
- Application: `INutritionCatalog`; queries MediatR `GetNutritionTablesQuery`, `SearchFoodsQuery`, `CalculateNutritionQuery` (em `Features/Nutrition`). Dados globais: **nao exigem tenant**.
- Infrastructure (`Nutrition/`): `NutritionCatalog` singleton em memoria; TACO embutida (`Data/taco.json`, `taco-measures.json`); demais tabelas via CSV (`ExternalTableLoader`).
- Web: `Components/Pages/Nutricao/CalculadoraNutricional.razor`.

## Dados e licencas

- **TACO** 4a ed. (NEPA/UNICAMP): embutida, 597 alimentos, gerada por `tools/nutrition/Convert-Taco.ps1`.
- **IBGE** POF 2008-2009 (dados publicos): embutida, 1.970 alimentos/preparacoes com medidas caseiras oficiais, gerada por `tools/nutrition/convert_ibge.py`.
- Medidas caseiras da TACO: derivadas das medidas oficiais do IBGE (`taco-measures-map.json` + `build_taco_measures.py`).
- **Tucunduva, Dietbox, TBCA**: nao redistribuiveis (TBCA = CC BY-NC-ND, sem download em massa). O usuario importa CSV na tela `/nutricao`; o arquivo e validado (linhas invalidas listadas, tabela atual preservada se falhar) e salvo em `App_Data/nutrition-tables/<tabela>.csv` (volume `gestoque-nutrition-tables` no Docker).
- Validacao: rejeita texto nao numerico, id repetido, kcal > 950 e macros > 110 g/100 g; avisa quando energia nao bate com os macros.
- Alimentos "em analise" na TACO (ex.: leite integral) vem sem macros; a tela avisa que o total esta subestimado.
## Testes

`tests/Gestoque.Tests/NutritionTests.cs` (dominio, catalogo, CSV externo, handlers).


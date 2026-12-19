# Tabelas nutricionais

Dados usados pela **Calculadora Nutricional** (`/nutricao`). Todos os valores são **por 100 g**.

| Tabela | Situação |
|---|---|
| **TACO** (NEPA/UNICAMP, 4ª ed.) | Embutida: 597 alimentos. Gerada por `Convert-Taco.ps1`. Medidas caseiras vindas do IBGE (ver abaixo). |
| **IBGE** (POF 2008-2009) | Embutida: 1.970 alimentos/preparações, com medidas caseiras oficiais. Dados públicos do IBGE, gerados por `convert_ibge.py`. |
| **Sônia Tucunduva**, **Dietbox**, **TBCA** | **Não acompanham o sistema** (Tucunduva e Dietbox são proprietárias; TBCA é CC BY-NC-ND e só tem consulta página a página, sem download em massa). Importe o seu CSV pela tela (ver abaixo). |

## Importar Sônia Tucunduva / Dietbox / TBCA (pela tela)

1. Abra `/nutricao` e clique na tabela desejada.
2. Em "Importar tabela (CSV)", baixe o **modelo**, preencha com os dados a que você tem acesso (exportação do Dietbox, planilha da TBCA etc.) e envie o arquivo.
3. O arquivo é **validado antes de salvar**; o relatório mostra linhas ignoradas (com o motivo) e avisos. Se houver erro, a tabela atual não muda.

A tabela importada fica salva em `App_Data/nutrition-tables/<tabela>.csv` (no Docker, volume `gestoque-nutrition-tables`) e sobrevive a reinícios.
Também dá para copiar o arquivo direto para essa pasta (`sonia-tucunduva.csv`, `dietbox.csv`, `tbca.csv`) e reiniciar; a pasta pode ser trocada em `Nutrition:ExternalTablesPath`.

### Formato do CSV

- Codificação UTF-8 ou o "CSV" padrão do Excel (ISO-8859-1): ambos são aceitos. Separador `;`, `,` ou TAB; decimais com vírgula ou ponto.
- Colunas (cabeçalho em português ou inglês; só `nome` é obrigatória, mas informe ao menos um macronutriente):
  `id`, `nome`, `categoria`, `kcal`, `proteina`, `lipidios`, `gordura_saturada`, `carboidrato`, `fibra`, `sodio`, `colesterol`, `calcio`, `ferro`, `potassio`, `vitamina_c`, `medidas`.
- `medidas`: `fatia:15|colher de sopa:12,5` (nome:gramas, separados por `|`).
- Vazio, `NA`, `Tr`, `*` ou `-` = "não informado" (vale 0).

### O que é rejeitado (a linha é ignorada e listada no relatório)

- Texto que não é número (ex.: `abc` em `kcal`), linha sem nome, `id` repetido.
- Valores fisicamente impossíveis: energia > 950 kcal/100 g, ou proteína + lipídios + carboidrato > 110 g/100 g (geralmente valores por porção em vez de por 100 g).

Gera **aviso** (importa, mas pede conferência) quando a energia difere muito do calculado pelos macros (4/4/9 kcal/g), ou quando uma medida caseira está mal formatada.

## Regenerar as tabelas embutidas

```powershell
# TACO — fonte: https://github.com/marcelosanto/tabela_taco (TACO.json, licença MIT)
./tools/nutrition/Convert-Taco.ps1 -InputPath ./TACO.json

# IBGE — fonte: https://ftp.ibge.gov.br/Orcamentos_Familiares/Pesquisa_de_Orcamentos_Familiares_2008_2009/
#   Tabelas_de_Composicao_Nutricional_dos_Alimentos_Consumidos_no_Brasil/tabelacompleta.zip
#   Tabela_de_Medidas_Referidas_para_os_Alimentos_Consumidos_no_Brasil/tabelamedidas.zip
pip install xlrd
python tools/nutrition/convert_ibge.py --composicao tabelacompleta.xls --medidas tabelamedidas.xls

# Medidas caseiras da TACO (a TACO não publica medidas): aplica as medidas oficiais do IBGE ao alimento equivalente
python tools/nutrition/build_taco_measures.py   # usa taco-measures-map.json
```

O `convert_ibge.py` descarta linhas fisicamente impossíveis da fonte (hoje apenas "Rosca recheada", com 130 g de macros em 100 g) e informa o que descartou. Ao subir, o sistema **recusa** tabelas embutidas inválidas em vez de servir números errados.

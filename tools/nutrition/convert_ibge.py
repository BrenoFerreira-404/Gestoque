#!/usr/bin/env python3
"""
Converte as tabelas publicas do IBGE (POF 2008-2009) para o CSV do Gestoque.

Fontes (publicas, IBGE - Diretoria de Pesquisas):
  * Tabela de Composicao Nutricional dos Alimentos Consumidos no Brasil  -> tabelacompleta.xls
  * Tabela de Medidas Referidas para os Alimentos Consumidos no Brasil   -> tabelamedidas.xls
  https://ftp.ibge.gov.br/Orcamentos_Familiares/Pesquisa_de_Orcamentos_Familiares_2008_2009/

Uso:
  pip install xlrd
  python tools/nutrition/convert_ibge.py --composicao tabelacompleta.xls --medidas tabelamedidas.xls

Gera src/Gestoque.Infrastructure/Nutrition/Data/ibge.csv (valores por 100 g, separador ';', decimal ponto).
Cada linha da tabela do IBGE e um par alimento x preparacao (ex.: "Abobora, frito(a)").
"-" na fonte significa "nao informado" e vira celula vazia.
"""
import argparse
import collections
import csv
import os
import sys

import xlrd

# Colunas da planilha de composicao (indice zero) -> coluna do CSV do Gestoque.
COMPOSITION_COLUMNS = {
    6: "kcal",
    7: "proteina",
    8: "lipidios",
    35: "gordura_saturada",
    9: "carboidrato",
    10: "fibra",
    16: "sodio",
    34: "colesterol",
    11: "calcio",
    15: "ferro",
    18: "potassio",
    33: "vitamina_c",
}
OUTPUT_COLUMNS = ["id", "nome", "categoria", "kcal", "proteina", "lipidios", "gordura_saturada",
                  "carboidrato", "fibra", "sodio", "colesterol", "calcio", "ferro", "potassio",
                  "vitamina_c", "medidas"]
NOT_APPLICABLE = "NAO SE APLICA"
# Mesmos limites que o importador do Gestoque aplica (NutritionCsvParser): acima disso o dado e fisicamente impossivel.
MAX_KCAL_PER_100G = 950
MAX_MACRO_GRAMS_PER_100G = 110

# Unidades de peso/volume (nao sao medidas caseiras).
WEIGHT_UNITS = {"grama", "quilo", "mililitro", "litro"}


def is_number(value):
    return isinstance(value, float)


def code(value):
    return str(int(value))


def clean(text):
    return " ".join(str(text).replace("-\n", "").replace("\n", " ").split())


def number(value):
    """Celula numerica -> texto com ponto decimal; '-' / vazio -> ''."""
    if not is_number(value):
        return ""
    if value < 0:
        return "0"
    return ("%.4f" % value).rstrip("0").rstrip(".") or "0"


def read_measures(path):
    """Retorna (medidas por (alimento, preparacao), nome e categoria por alimento, conflitos)."""
    workbook = xlrd.open_workbook(path)
    measures = collections.defaultdict(dict)
    names = {}
    categories = {}
    conflicts = 0

    category = ""  # as abas sao partes sequenciais da mesma tabela: a categoria continua entre elas
    for sheet in workbook.sheets():
        for row_index in range(sheet.nrows):
            row = [cell.value for cell in sheet.row(row_index)]
            if not is_number(row[0]):
                # Linha de categoria: so a primeira coluna preenchida.
                text = clean(row[0])
                if text and all(str(v).strip() == "" for v in row[1:]) and not text.startswith(("Fonte", "Tabela")):
                    category = text
                continue

            food, prep = code(row[0]), code(row[2])
            names.setdefault(food, clean(row[1]))
            if category:
                categories.setdefault(food, category)

            measure_name = clean(row[5]).lower()
            grams = row[8]
            if not measure_name or measure_name in WEIGHT_UNITS or not is_number(grams) or grams <= 0:
                continue

            existing = measures[(food, prep)].get(measure_name)
            if existing is None:
                measures[(food, prep)][measure_name] = grams
            elif abs(existing - grams) > 0.01:
                conflicts += 1  # mantem o primeiro valor informado

    # Alimentos que nao apareceram sob nenhum titulo herdam a categoria majoritaria do mesmo prefixo de codigo.
    return measures, names, categories, conflicts


def infer_categories(categories, foods):
    by_prefix = collections.defaultdict(collections.Counter)
    for food, category in categories.items():
        by_prefix[food[:3]][category] += 1
    result = dict(categories)
    for food in foods:
        if food not in result and by_prefix.get(food[:3]):
            result[food] = by_prefix[food[:3]].most_common(1)[0][0]
    return result


def build_name(food_name, prep_name):
    prep = clean(prep_name)
    if not prep or prep.upper() == NOT_APPLICABLE:
        return food_name
    return "%s, %s" % (food_name, prep.lower())


def sentence_case(text):
    text = clean(text).lower()
    return text[:1].upper() + text[1:]


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--composicao", required=True, help="tabelacompleta.xls")
    parser.add_argument("--medidas", required=True, help="tabelamedidas.xls")
    parser.add_argument("--saida", default=os.path.join(
        os.path.dirname(os.path.abspath(__file__)), "..", "..", "src", "Gestoque.Infrastructure",
        "Nutrition", "Data", "ibge.csv"))
    args = parser.parse_args()

    measures, names, categories, conflicts = read_measures(args.medidas)

    composition = xlrd.open_workbook(args.composicao).sheet_by_index(0)
    foods_in_composition = {code(composition.cell_value(r, 0)) for r in range(composition.nrows) if is_number(composition.cell_value(r, 0))}
    categories = infer_categories(categories, foods_in_composition)
    out_rows = []
    seen = set()
    skipped_no_macros = 0
    dropped = []

    for row_index in range(composition.nrows):
        row = [cell.value for cell in composition.row(row_index)]
        if not is_number(row[0]) or not is_number(row[2]):
            continue

        food, prep = code(row[0]), code(row[2])
        food_id = "%s-%s" % (food, prep)
        if food_id in seen:
            continue
        seen.add(food_id)

        values = {name: number(row[index]) for index, name in
                  ((i, n) for i, n in COMPOSITION_COLUMNS.items())}
        if not any(values[key] for key in ("kcal", "proteina", "lipidios", "carboidrato")) and \
                not any(values[key] != "" for key in ("kcal", "proteina", "lipidios", "carboidrato")):
            skipped_no_macros += 1

        macro_grams = sum(float(values[k] or 0) for k in ("proteina", "lipidios", "carboidrato"))
        if float(values["kcal"] or 0) > MAX_KCAL_PER_100G or macro_grams > MAX_MACRO_GRAMS_PER_100G:
            dropped.append("%s (%s): kcal=%s, P+L+C=%.1f g/100 g" % (build_name(names.get(food) or sentence_case(row[1]), row[3]), food_id, values["kcal"], macro_grams))
            continue

        # O nome da tabela de medidas tem acentuacao correta; a de composicao vem em MAIUSCULAS sem acento.
        food_name = names.get(food) or sentence_case(row[1])
        measure_items = measures.get((food, prep), {})
        measure_text = "|".join(
            "%s:%s" % (name, number(grams)) for name, grams in sorted(measure_items.items(), key=lambda kv: kv[1]))

        out_rows.append({
            "id": food_id,
            "nome": build_name(food_name, row[3]),
            "categoria": categories.get(food, ""),
            **values,
            "medidas": measure_text,
        })

    out_rows.sort(key=lambda r: r["nome"].lower())
    output = os.path.abspath(args.saida)
    os.makedirs(os.path.dirname(output), exist_ok=True)
    with open(output, "w", encoding="utf-8", newline="") as handle:
        writer = csv.DictWriter(handle, fieldnames=OUTPUT_COLUMNS, delimiter=";", lineterminator="\n")
        writer.writeheader()
        writer.writerows(out_rows)

    with_measures = sum(1 for r in out_rows if r["medidas"])
    print("Gerado %s" % output)
    print("  alimentos/preparacoes: %d | com medidas caseiras: %d | sem nenhum macronutriente: %d | conflitos de medida: %d | descartados: %d"
          % (len(out_rows), with_measures, skipped_no_macros, conflicts, len(dropped)))
    for item in dropped:
        print("  DESCARTADO (valor fisicamente impossivel na fonte IBGE): %s" % item)
    return 0


if __name__ == "__main__":
    sys.exit(main())



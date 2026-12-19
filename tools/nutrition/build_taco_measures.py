#!/usr/bin/env python3
"""
Gera taco-measures.json (medidas caseiras dos alimentos da TACO) a partir das medidas OFICIAIS do IBGE.

A TACO nao publica medidas caseiras. Em vez de estimar, cada alimento da TACO e ligado (taco-measures-map.json)
ao alimento equivalente da Tabela de Medidas Referidas do IBGE ja convertida em ibge.csv
(rode antes convert_ibge.py). Alimentos sem equivalente claro ficam sem medida caseira.

Uso: python tools/nutrition/build_taco_measures.py
"""
import csv
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
DATA = os.path.join(HERE, "..", "..", "src", "Gestoque.Infrastructure", "Nutrition", "Data")


def main():
    with open(os.path.join(DATA, "taco.json"), encoding="utf-8-sig") as handle:
        taco_names = {food["name"] for food in json.load(handle)["foods"]}

    with open(os.path.join(DATA, "ibge.csv"), encoding="utf-8-sig", newline="") as handle:
        ibge = {row["id"]: row for row in csv.DictReader(handle, delimiter=";")}

    with open(os.path.join(HERE, "taco-measures-map.json"), encoding="utf-8-sig") as handle:
        mapping = {k: v for k, v in json.load(handle).items() if not k.startswith("_")}

    foods, problems = [], []
    for taco_name, ibge_id in mapping.items():
        if taco_name not in taco_names:
            problems.append("alimento TACO inexistente: %s" % taco_name)
            continue
        row = ibge.get(ibge_id)
        if row is None:
            problems.append("id IBGE inexistente: %s (%s)" % (ibge_id, taco_name))
            continue
        measures = []
        for part in filter(None, row["medidas"].split("|")):
            name, grams = part.rsplit(":", 1)
            measures.append({"name": name, "grams": float(grams) if "." in grams else int(grams)})
        if not measures:
            problems.append("sem medidas no IBGE: %s -> %s (%s)" % (taco_name, ibge_id, row["nome"]))
            continue
        foods.append({"food": taco_name, "ibge": "%s - %s" % (ibge_id, row["nome"]), "measures": measures})

    document = {
        "source": "TACO",
        "note": "Medidas caseiras OFICIAIS do IBGE (Tabela de Medidas Referidas para os Alimentos Consumidos no Brasil, "
                "POF 2008-2009) aplicadas ao alimento equivalente da TACO (campo 'ibge'). O peso real varia com marca, "
                "tamanho e preparo. Gerado por tools/nutrition/build_taco_measures.py.",
        "foods": foods,
    }
    output = os.path.abspath(os.path.join(DATA, "taco-measures.json"))
    with open(output, "w", encoding="utf-8-sig", newline="\n") as handle:
        json.dump(document, handle, ensure_ascii=False, indent=1)
        handle.write("\n")

    print("Gerado %s: %d alimentos com medidas" % (output, len(foods)))
    for problem in problems:
        print("  AVISO: " + problem)
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())

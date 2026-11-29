# -*- coding: utf-8 -*-
"""
Herhalingen zoeken in een verkenning (Marco 29-11 17:24: "slim om dubbele logregels op te zoeken, daar kan je een hoop voordeel mee behalen").

WAT: leest een voortgang.json (module 2) en/of een baanverkenner-log en toont wat er dubbel gedaan is:
  - kortsluitingen die met precies dezelfde stand meer dan eens gereden zijn (Aantal > 1);
  - kortsluitingen waarvoor de kortsluitproef de oplossing al wist en die daarna toch opnieuw gereden zijn;
  - taken die vaker dan eens begonnen zijn (zelfde omschrijving);
  - de geschatte tijd die dat kostte.
WAAROM: elke herhaling is een kandidaat voor een verbetering van het algoritme. Gebruik: python3 Tools/herhalingen.py voortgang.json [baanverkenner-log.txt]
"""
import json, re, sys
from collections import Counter, defaultdict
from datetime import datetime


def voortgang(pad):
    d = json.load(open(pad, encoding="utf-8-sig"))
    k = d.get("Module2") or {}
    stappen = k.get("Stappen", [])
    opl = set(k.get("ProefOplossingen", []))
    print(f"== {pad}: {len(stappen)} stappen, {k.get('Ritten')} ritten, {k.get('Kortsluitingen')} kortsluitingen")
    print("-- kortsluitingen met dezelfde stand meer dan eens gereden:")
    n = 0
    for s in stappen:
        if s["Uitkomst"] < 0 and not s.get("Afgeleid") and s.get("Aantal", 1) > 1:
            weet = [o for o in opl if o.startswith(f"{s['Melder']}|{s['Richting']}|")]
            print(f"   {s['Via']:>4} -> {s['Melder']:<4} {s['Richting']:<9} {s['Aantal']}x  stand afbuigend {s['Stand']}"
                  + (f"   (kortsluitproef wist al: {', '.join(weet)})" if weet else ""))
            n += s["Aantal"] - 1
    print(f"   = {n} overbodige kortsluitritten (plus de kortsluitproef erna: ~{3 * n} extra kortsluitingen)")
    print("-- per ingang meerdere kortsluitstanden (halveren met een al bekende oplossing?):")
    per = defaultdict(list)
    for s in stappen:
        if s["Uitkomst"] < 0 and not s.get("Afgeleid"): per[(s["Via"], s["Melder"], s["Richting"])].append(s)
    for (v, m, r), l in per.items():
        weet = [o for o in opl if o.startswith(f"{m}|{r}|")]
        if len(l) > 2 or (len(l) > 1 and weet):
            print(f"   {v:>4} -> {m:<4} {r:<9} {len(l)} standen, samen {sum(x.get('Aantal', 1) for x in l)}x" + (f"   (kortsluitproef: {', '.join(weet)})" if weet else ""))


def log(pad):
    regels = open(pad, encoding="utf-8-sig").read().splitlines()
    print(f"== {pad}: {len(regels)} regels")
    taken = Counter()
    kort = Counter()
    for r in regels:
        m = re.search(r"Taak: (.*)$", r)
        if m: taken[m.group(1)] += 1
        m = re.search(r"KORTSLUITING na melder (\d+) \((\w+)\)", r)
        if m: kort[m.group(0)] += 1
    print("-- taken die meer dan eens begonnen:")
    for t, c in taken.most_common():
        if c > 1: print(f"   {c}x  {t[:150]}")
    print("-- kortsluitingen per plek:")
    for t, c in kort.most_common():
        if c > 1: print(f"   {c}x  {t}")
    tijden = [datetime.strptime(r[:23], "%Y-%m-%d %H:%M:%S.%f") for r in regels if re.match(r"\d{4}-\d\d-\d\d ", r)]
    if tijden: print(f"-- duur van dit log: {(tijden[-1] - tijden[0]).total_seconds() / 60:.0f} min")


if __name__ == "__main__":
    for p in sys.argv[1:]:
        (voortgang if p.endswith(".json") else log)(p)

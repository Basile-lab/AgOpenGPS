# Decoupage parcelle (version modifiee d'AgOpenGPS)

Cette branche `decoupe-parcelle` est la version officielle d'AgOpenGPS **6.8.6** avec un outil en plus :
**Outils du champ → Decoupage parcelle**.

## Ce que fait l'outil

- Le champ ouvert est dessine. On touche le **bord de reference**.
- Le cap de la ligne est calcule (modifiable) ; le bouton **Inverser cote** change le cote de depart.
- On saisit la **surface de la partie A** (en ha) : la ligne de coupe, parallele au bord, est placee pour obtenir cette surface.
- **Creer les parcelles** copie le dossier du champ en `<champ> decoupe A x,xxha` (et `... decoupe B ...`).
  Seule la limite change dans les copies ; la fourriere (Headland.txt) et les jalonnages (Tram.txt) sont supprimes car ils ne correspondent plus.
- **Le champ d'origine n'est jamais modifie.**

Limite : sur un champ tres concave coupe en plusieurs morceaux, les morceaux d'une meme partie sont relies par un trait le long de la ligne de coupe.

## Fichiers ajoutes / modifies

| Fichier | Role |
|---|---|
| `SourceCode/GPS/Classes/FieldSplitter.cs` | Calcul (decoupe, surfaces) |
| `SourceCode/GPS/Forms/Field/FormSplitField.cs` | Fenetre de l'outil |
| `SourceCode/GPS/Forms/FormGPS.SplitField.cs` | Entree dans le menu |
| `SourceCode/GPS/Forms/FormGPS.cs` | **Une seule ligne ajoutee** : `AddSplitFieldMenuItem();` |
| `.github/workflows/build-decoupe.yml` | Compilation automatique, dossier AgOpenGPS pret a copier |
| `.github/workflows/check-upstream.yml` | Verification quotidienne d'une nouvelle version officielle |

## Recuperer le programme compile

Section **Releases** de la page du depot (a droite) : telecharger `AgOpenGPS-decoupe-parcelle.zip`.
Lien direct vers la derniere version : https://github.com/Basile-lab/AgOpenGPS/releases/latest/download/AgOpenGPS-decoupe-parcelle.zip

## Passer a une nouvelle version officielle

1. Partir du nouveau tag officiel (ex. `6.8.7`) dans une nouvelle branche.
2. Recopier les 3 fichiers ajoutes et la ligne `AddSplitFieldMenuItem();` dans le constructeur de `FormGPS`.
3. Mettre la nouvelle version dans `.github/upstream-base.txt`.

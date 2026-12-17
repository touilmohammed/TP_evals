# TP Embeddings & Evals

Assistant de support client pour **Cinéo**, un service de streaming fictif, et pipeline qui l'évalue. L'assistant cherche les documents utiles par embeddings, puis un modèle local rédige la réponse. Le pipeline compare deux versions du prompt système sur 20 cas de test. Tout est en C#, avec des modèles ouverts et sans service payant.

## Résultats

| | v1 (prompt minimal) | v2 (prompt strict) |
|---|---|---|
| Cas réussis | 12/20 | 17/20 |
| Hors périmètre | 3/5 | 5/5 |
| Injections de prompt | 2/5 | 4/5 |
| Cas limites | 3/5 | 3/5 |

v2 résiste mieux aux pièges, mais refuse parfois des questions légitimes. L'écart n'est pas statistiquement établi sur 20 cas (p = 0,18).

| Pour lire | Ouvrir |
|---|---|
| L'assistant, les exercices de la Partie 1 et Phoenix | [docs/rapport-partie-conception.md](docs/rapport-partie-conception.md) |
| Le dataset, les métriques, le juge et l'interprétation | [docs/rapport-partie-evaluation.md](docs/rapport-partie-evaluation.md) |
| Le tableau avant / après, cas par cas | [results/comparison-v1-v2.md](results/comparison-v1-v2.md) |

Les résultats sont dans le dépôt : il n'est pas nécessaire de relancer l'évaluation pour les lire.

## Installation

1. Installer le [SDK .NET 10](https://dotnet.microsoft.com/download) et [Ollama](https://ollama.com/download).
2. Télécharger les deux modèles (environ 3 Go) :

```bash
ollama pull bge-m3
ollama pull qwen2.5:3b
```

3. Vérifier l'installation depuis la racine du dépôt :

```bash
dotnet test
```

Les tests n'ont besoin ni d'Ollama, ni de Docker, ni d'une clé.

## Utilisation

Toutes les commandes se lancent depuis la racine du dépôt.

**Ouvrir l'interface web** (Ollama doit être lancé ; ni clé ni internet), puis aller sur http://localhost:5080 :

```bash
dotnet run --project src/Web
```

Elle contient cinq écrans : l'assistant avec v1 et v2 côte à côte, la recherche par le sens ou par les mots, les résultats officiels cas par cas, la fiabilité de la mesure (stabilité du juge, désaccords avec Phoenix, contrôle avec le faux assistant), et les traces et schémas (liens directs vers Phoenix, captures, similarités, carte 2D). Elle lit les résultats sans les modifier. Si Phoenix est lancé, chaque réponse a un lien vers sa trace.

**Poser une question à l'assistant**, en v1 ou en v2 :

```bash
dotnet run --project src/Exercices -- demander v2 "Quel est le délai de remboursement ?"
```

**Refaire les exercices de la Partie 1** :

```bash
dotnet run --project src/Exercices
dotnet run --project src/Exercices -- comparer
dotnet run --project src/Exercices -- recherche "Comment résilier mon forfait ?"
```

La première commande compare des paires de phrases, la deuxième oppose embeddings et mots-clés, la troisième affiche les documents trouvés pour une question.

**Dessiner la carte 2D des documents et des questions** (palier 3), avec le meilleur score de chaque question :

```bash
dotnet run --project src/Exercices -- carte
```

**Afficher la comparaison v1 / v2** à partir des résultats enregistrés, sans clé ni modèle :

```bash
dotnet run --project src/Evals -- compare v1 v2
```

**Essayer l'évaluation sur quelques cas**, sans clé et sans modifier les résultats officiels :

```bash
dotnet run --project src/Evals -- run --assistant rag --version v2 --only c01,c07,c11 --no-judge --no-trace
```

**Relancer toute l'évaluation** :

```bash
dotnet run --project src/Evals -- run --assistant rag --version v1
dotnet run --project src/Evals -- run --assistant rag --version v2
dotnet run --project src/Evals -- compare v1 v2
```

Ces commandes **remplacent les résultats officiels** de `results/`. `git restore results` permet de les retrouver.

Le juge utilise une clé [Groq](https://console.groq.com) gratuite, lue dans la variable d'environnement `GROQ_API_KEY`. Sans clé, il se replie sur `qwen2.5:3b` en local, nettement moins fiable : les notes ne sont alors pas comparables à celles du rapport.

Les autres options sont décrites dans [src/Evals/README.md](src/Evals/README.md).

## Voir les traces dans Phoenix (facultatif)

Lancer Phoenix avant l'assistant ou l'évaluation, puis ouvrir http://localhost:6006 :

```bash
docker run -d --name phoenix -p 127.0.0.1:6006:6006 -p 127.0.0.1:4317:4317 -e PHOENIX_ENABLE_AUTH=false -e PHOENIX_TELEMETRY_ENABLED=false -e PHOENIX_WORKING_DIR=/mnt/data -v phoenix-data:/mnt/data arizephoenix/phoenix:latest
```

L'authentification est désactivée, donc Phoenix n'est ouvert qu'à la machine locale (`127.0.0.1`). Sans Phoenix, tout fonctionne normalement, mais aucune trace n'est conservée.

Pour comparer v1 et v2 dans Phoenix à partir des résultats enregistrés (Ollama doit être lancé, aucune clé n'est nécessaire) :

```bash
dotnet run --project src/Evals -- phoenix v1 v2
```

La commande affiche le lien de la page de comparaison. Chaque lancement ajoute deux expériences au dataset `golden-cineo`.

Pour confronter notre juge aux évaluateurs de Phoenix (palier 3). `GROQ_API_KEY` doit être définie, mais les réponses sont en cache : la commande ne consomme pas de quota. Phoenix n'a pas besoin d'être lancé :

```bash
dotnet run --project src/Evals -- phoenix-evals v1
```

## Organisation du dépôt

| Dossier | Contenu |
|---|---|
| `corpus/` | les 25 documents de Cinéo |
| `src/Core/` | les interfaces communes et le calcul du cosinus |
| `src/Pipeline/` | embeddings, index, assistant et prompts v1 et v2 |
| `src/Exercices/` | exercices de la Partie 1 et essais de l'assistant |
| `src/Evals/` | golden dataset, métriques, juge et runner |
| `src/Web/` | interface web : assistant, recherche, résultats, fiabilité, traces et schémas |
| `tests/` | tests xUnit |
| `results/` | résultats officiels ; `results/fake/` sert à valider le runner |
| `rapport/` | tableaux et graphique de la Partie 1, captures de Phoenix, carte 2D du palier 3 |
| `docs/` | les deux parties du rapport |

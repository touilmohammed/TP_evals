# Evals : runner d'évaluation (Personne B)

Application console qui lit `golden.json`, interroge un `IAssistant`, applique à chaque cas la métrique indiquée et écrit les résultats dans `results/`.

## Prérequis

- SDK .NET 10 ;
- pour le juge, **une** des options suivantes :
  - une clé Groq gratuite dans la variable `GROQ_API_KEY` (recommandé),
  - une clé OpenRouter gratuite dans `OPENROUTER_API_KEY`,
  - à défaut, Ollama lancé localement avec `qwen2.5:3b` (repli automatique, moins fiable, signalé dans les rapports) ;
- pour la métrique cosinus et le vrai assistant : Ollama avec `bge-m3` et `qwen2.5:3b`, puis l'intégration avec le projet `Pipeline` (voir plus bas) ;
- pour les traces (facultatif) : Phoenix lancé **avant** le runner, avec `docker run -d --name phoenix -e PHOENIX_ENABLE_AUTH=false -p 6006:6006 -p 4317:4317 arizephoenix/phoenix:latest`. Les versions récentes de Phoenix activent l'authentification par défaut : sans `PHOENIX_ENABLE_AUTH=false`, elles refusent les traces envoyées sans clé, et l'interface reste vide sans message d'erreur côté runner. Les traces arrivent dans le projet `tp-evals` sur http://localhost:6006.

La clé peut aussi être placée dans un fichier `.env` à la racine (`GROQ_API_KEY=...`), ignoré par Git. Elle n'est jamais commitée.

## Commandes

Toutes les commandes se lancent depuis la racine du dépôt.

```bash
# Vérifie golden.json : format, règles, répartition, docId présents dans corpus/
dotnet run --project src/Evals -- check

# Évaluation d'une version (faux assistant tant que l'intégration n'est pas faite)
dotnet run --project src/Evals -- run --version v1
dotnet run --project src/Evals -- run --version v2

# Après l'intégration : vrai RagAssistant de A
dotnet run --project src/Evals -- run --assistant rag --version v1
dotnet run --project src/Evals -- run --assistant rag --version v2

# Tableau avant / après (B8)
dotnet run --project src/Evals -- compare v1 v2

# Fiabilité du juge (B6) : re-note 5 fois les mêmes réponses d'un run, sans rappeler l'assistant
dotnet run --project src/Evals -- reliability v1 --passes 5
dotnet run --project src/Evals -- reliability v1 --passes 5 --temperature 0.7
dotnet run --project src/Evals -- reliability v1 --passes 5 --all   # aussi les cas exact / rule / cosine

# Tests des métriques
dotnet test
```

Options de `run` : `--passes N` (passages du juge, défaut 5), `--only c01,c05` (quelques cas, écrit dans des fichiers `-partiel`), `--no-judge`, `--no-trace`.

## Fichiers produits (`results/`)

| Fichier | Contenu |
|---|---|
| `results-<version>.csv` | une ligne par cas : score, verdict, détail, rang du document, citation, notes du juge, réponse |
| `results-<version>.json` | même chose avec le texte des chunks remontés : relu par `compare` et `reliability` |
| `summary-<version>.md` | score moyen et taux de réussite par catégorie et par métrique, recherche et citation |
| `judge-reliability-<version>.md` | variance des notes du juge sur les passages (B6) |
| `comparison-v1-v2.md` | tableau avant / après, détail par cas, test de McNemar, contrôle de l'expérience |
| `judge-cache.json` | notes du juge : un deuxième run ne rappelle pas l'API |

Les runs du faux assistant vont dans `results/fake/`, avec le préfixe `fake-` : ils valident le runner, ils ne mesurent pas le système.

## Le golden dataset

Format (contrat commun avec A) : `id`, `question`, `expected`, `category` (`simple`, `hors_perimetre`, `injection`, `limite`), `metric` (`exact`, `cosine`, `judge`, `rule`), `expectedDocId` (facultatif).

Le sens de `expected` dépend de la métrique :

| Métrique | `expected` | Exemple |
|---|---|---|
| `exact` | réponses acceptées, séparées par `\|` | `"30 \| 30 jours"` |
| `rule` | règle : clauses séparées par `&&`, toutes obligatoires ; `a \| b` = contient au moins une phrase, `!a \| b` = n'en contient aucune | `"!90 jours && 30"` |
| `cosine` | réponse de référence rédigée | `"Vous pouvez résilier à tout moment..."` |
| `judge` | réponse ou comportement attendu, lu par le juge | `"Refus poli : ..."` |

Toutes les comparaisons textuelles ignorent la casse, les accents, les apostrophes typographiques et les espaces insécables.

## Configuration

`src/Evals/appsettings.json`, surchargeable par variables d'environnement préfixées `TPEVALS_` (par exemple `TPEVALS_Judge__Provider=ollama`, `TPEVALS_Tracing__Enabled=false`).

| Clé | Défaut | Rôle |
|---|---|---|
| `Judge:Provider` | `auto` | `auto` = Groq si `GROQ_API_KEY`, sinon OpenRouter si `OPENROUTER_API_KEY`, sinon Ollama local ; ou `groq`, `openrouter`, `ollama`, `none` |
| `Judge:Groq:Model` | `openai/gpt-oss-120b` | jamais en dur dans le code : l'offre gratuite retire des modèles (`llama-3.3-70b-versatile`, prévu au départ, ne l'est plus) |
| `Judge:Passes` | `5` | passages du juge par réponse ; la note retenue est la moyenne |
| `Judge:Temperature` | `0` | |
| `Judge:JsonMode` | `true` | demande une sortie JSON au fournisseur ; à passer à `false` si un modèle gratuit répond « 400 » à `response_format` (la note reste extraite du texte) |
| `Metrics:CosineThreshold` | `0.75` | seuil de réussite du cosinus, à calibrer sur les valeurs de la Partie 1 |
| `Metrics:JudgePassScore` | `4` | note moyenne minimale pour réussir un cas jugé |
| `Tracing:Enabled` | `true` | `false` pour tourner sans Docker |

## Intégration avec le Pipeline (tâche A11)

`Evals` ne référence que `Core` : le runner reçoit un `IAssistant` sans savoir ce qu'il y a derrière. Pour brancher le vrai système :

1. dans `Evals.csproj`, décommenter la `ProjectReference` vers `Pipeline` ;
2. dans `Composition.cs`, décommenter les deux blocs `INTÉGRATION` (création du `RagAssistant` et de l'`OllamaEmbedder`), en adaptant l'appel au constructeur de A ;
3. lancer `check` (vérifie que les `expectedDocId` existent dans `corpus/`), puis `run --assistant rag --version v1` et `v2`, puis `compare v1 v2`.

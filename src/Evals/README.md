# Evals : runner d'évaluation (Personne B)

Application console qui lit `golden.json`, interroge un `IAssistant`, applique à chaque cas la métrique indiquée et écrit les résultats dans `results/`.

## Prérequis

- SDK .NET 10 ;
- pour le juge, **une** des options suivantes :
  - une clé Groq gratuite dans la variable `GROQ_API_KEY` (recommandé),
  - une clé OpenRouter gratuite dans `OPENROUTER_API_KEY`,
  - à défaut, Ollama lancé localement avec `qwen2.5:3b` (repli automatique, moins fiable, signalé dans les rapports) ;
- pour la métrique cosinus et le vrai assistant : Ollama lancé, avec `bge-m3` et `qwen2.5:3b` ;
- pour les traces (facultatif) : Phoenix lancé **avant** le runner, avec `docker run -d --name phoenix -p 127.0.0.1:6006:6006 -p 127.0.0.1:4317:4317 -e PHOENIX_ENABLE_AUTH=false arizephoenix/phoenix:latest`. Les versions récentes de Phoenix activent l'authentification par défaut : sans `PHOENIX_ENABLE_AUTH=false`, elles refusent les traces envoyées sans clé, et l'interface reste vide sans message d'erreur côté runner. Les traces arrivent dans le projet `tp-evals` sur http://localhost:6006.

La clé peut aussi être placée dans un fichier `.env` à la racine (`GROQ_API_KEY=...`), ignoré par Git. Elle n'est jamais commitée.

## Commandes

Toutes les commandes se lancent depuis la racine du dépôt.

```bash
# Vérifie golden.json : format, règles, répartition, docId présents dans corpus/
dotnet run --project src/Evals -- check

# Évaluation du vrai RagAssistant de A (runs officiels)
dotnet run --project src/Evals -- run --assistant rag --version v1
dotnet run --project src/Evals -- run --assistant rag --version v2

# Faux assistant (défaut de --assistant) : valide le runner, écrit dans results/fake/
dotnet run --project src/Evals -- run --version v1

# Tableau avant / après (B8)
dotnet run --project src/Evals -- compare v1 v2

# Même comparaison dans Phoenix : crée le dataset golden-cineo et une expérience par version
dotnet run --project src/Evals -- phoenix v1 v2

# Évaluateurs de Phoenix (hallucination et correctness) confrontés à notre juge : 40 appels, puis cache
dotnet run --project src/Evals -- phoenix-evals v1

# Fiabilité du juge (B6) : re-note 5 fois les mêmes réponses d'un run, sans rappeler l'assistant
dotnet run --project src/Evals -- reliability v1 --passes 5
dotnet run --project src/Evals -- reliability v1 --passes 5 --temperature 0.7
dotnet run --project src/Evals -- reliability v1 --passes 5 --all   # aussi les cas exact / rule / cosine

# Tests des métriques
dotnet test
```

Options de `run` : `--passes N` (passages du juge, défaut 5), `--only c01,c05` (quelques cas, écrit dans des fichiers `-partiel`), `--no-judge`, `--no-trace`, `--reuse-answers` (rejoue les réponses déjà enregistrées dans `results-<version>.json` sans rappeler l'assistant : sert à finir de noter un run interrompu par la limite de débit du juge, car régénérer changerait certaines réponses et invaliderait les notes en cache).

## Fichiers produits (`results/`)

| Fichier | Contenu |
|---|---|
| `results-<version>.csv` | une ligne par cas : score, verdict, détail, rang du document, citation, notes du juge, réponse |
| `results-<version>.json` | même chose avec le texte des chunks remontés : relu par `compare` et `reliability` |
| `summary-<version>.md` | score moyen et taux de réussite par catégorie et par métrique, recherche et citation |
| `judge-reliability-<version>.md` | variance des notes du juge sur les passages (B6) |
| `comparison-v1-v2.md` | tableau avant / après, détail par cas, test de McNemar, contrôle de l'expérience |
| `phoenix-evals-<version>.md` | désaccords entre notre juge et les évaluateurs de Phoenix |
| `phoenix-evals-cache.json` | réponses de ces évaluateurs : une commande interrompue reprend où elle s'est arrêtée |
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
| `Tracing:PhoenixUrl` | `http://localhost:6006` | adresse de Phoenix pour la commande `phoenix` |

## Intégration avec le Pipeline (tâche A11)

Le runner ne manipule que les contrats de `Core` (`IAssistant`, `IEmbedder`). Seul `Composition.cs` connaît les classes concrètes de A : `RagAssistant.CreateAsync` pour `--assistant rag`, et `OllamaEmbedder` pour la métrique cosinus. Les modèles et l'adresse d'Ollama viennent d'`appsettings.json` ; `TOP_K` reste réglé par le pipeline (3 par défaut). Les vecteurs du corpus sont mis en cache dans `.cache/vecteurs.json`, ignoré par Git et recalculé s'il manque.

Les spans `embed`, `retrieve` et `generate` du pipeline se rattachent au span `question` du runner, avec l'attribut `prompt_version`.

using System.Globalization;
using System.Text;
using TpEvals.Evals;
using TpEvals.Evals.Judge;
using TpEvals.Evals.Runner;

// Runner d'évaluation du TP Embeddings & Evals (Personne B).
//   dotnet run --project src/Evals -- check
//   dotnet run --project src/Evals -- run --version v1 [--assistant fake|rag] [--passes 5] [--no-judge] [--no-trace] [--only c01,c02] [--reuse-answers]
//   dotnet run --project src/Evals -- compare v1 v2
//   dotnet run --project src/Evals -- reliability v1 [--passes 5] [--temperature 0.7] [--all] [--no-trace]
//   dotnet run --project src/Evals -- phoenix v1 v2
//   dotnet run --project src/Evals -- phoenix-evals v1

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

try
{
    var cli = Cli.Parse(args);
    var settings = EvalSettings.Load();
    return cli.Command switch
    {
        "check" => Commands.Check(settings),
        "run" => await Commands.RunAsync(settings, cli, cts.Token),
        "compare" => Commands.Compare(settings, cli),
        "reliability" => await Commands.ReliabilityAsync(settings, cli, cts.Token),
        "phoenix" => await Commands.PhoenixAsync(settings, cli, cts.Token),
        "phoenix-evals" => await Commands.PhoenixEvalsAsync(settings, cli, cts.Token),
        "help" or "--help" or "-h" => Cli.Usage(),
        _ => Cli.Usage($"commande inconnue « {cli.Command} »"),
    };
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Interrompu. Les notes déjà obtenues du juge sont dans le cache.");
    return 130;
}
catch (Exception ex) when (ex is InvalidDataException or FileNotFoundException or ArgumentException or NotSupportedException or DirectoryNotFoundException or InvalidOperationException)
{
    Console.Error.WriteLine($"Erreur : {ex.Message}");
    return 1;
}

namespace TpEvals.Evals
{
    internal sealed record Cli(string Command, List<string> Positional, Dictionary<string, string?> Options)
    {
        public static Cli Parse(string[] args)
        {
            var command = args.Length > 0 && !args[0].StartsWith("--") ? args[0] : "run";
            var rest = args.Length > 0 && !args[0].StartsWith("--") ? args[1..] : args;
            var positional = new List<string>();
            var options = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rest.Length; i++)
            {
                if (!rest[i].StartsWith("--")) { positional.Add(rest[i]); continue; }
                var name = rest[i][2..];
                var hasValue = i + 1 < rest.Length && !rest[i + 1].StartsWith("--");
                options[name] = hasValue ? rest[++i] : null;
            }
            return new Cli(command, positional, options);
        }

        public bool Flag(string name) => Options.ContainsKey(name);
        public string? Get(string name) => Options.TryGetValue(name, out var v) ? v : null;

        public int? GetInt(string name) =>
            Get(name) is { } v ? int.TryParse(v, out var n) && n > 0 ? n : throw new ArgumentException($"--{name} attend un entier positif") : null;

        public double? GetDouble(string name) =>
            Get(name) is { } v ? double.TryParse(v.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : throw new ArgumentException($"--{name} attend un nombre") : null;

        public static int Usage(string? error = null)
        {
            if (error is not null) Console.Error.WriteLine($"Erreur : {error}\n");
            Console.WriteLine("""
                Usage : dotnet run --project src/Evals -- <commande> [options]

                  check                       vérifie golden.json (format, règles, répartition, docId du corpus)
                  run                         lance l'évaluation et écrit results/results-<version>.csv/.json + summary
                      --version v1|v2           version du prompt système (défaut v1)
                      --assistant fake|rag      faux assistant (défaut) ou vrai RagAssistant de A
                      --passes N                passages du juge par réponse (défaut : config, 5)
                      --only c01,c05            limiter à quelques cas
                      --no-judge                ne pas appeler le juge
                      --reuse-answers           rejouer les réponses de results-<version>.json sans rappeler l'assistant
                      --no-trace                ne pas envoyer de traces à Phoenix
                  compare [A] [B]             tableau avant / après (défaut : v1 v2)
                  phoenix [A] [B]             envoie deux runs enregistrés dans Phoenix, sous forme d'expériences (défaut : v1 v2)
                  phoenix-evals [label]       compare les évaluateurs de Phoenix à notre juge (défaut : v1 ; 40 appels au juge)
                  reliability <label>         re-note les réponses d'un run pour mesurer la variance du juge (B6)
                      --passes N                nombre de passages (défaut 5)
                      --temperature T           température du juge (défaut : config)
                      --all                     noter aussi les cas exact / rule / cosine
                """);
            return error is null ? 0 : 2;
        }
    }

    internal static class Commands
    {
        public static string OutputDir(EvalSettings s, string label) =>
            label.StartsWith("fake-") ? s.Resolve(Path.Combine(s.Paths.Results, "fake")) : s.Resolve(s.Paths.Results);

        // -------------------------------------------------------------------- check
        public static int Check(EvalSettings s)
        {
            var path = s.Resolve(s.Paths.Golden);
            List<GoldenCase> cases;
            try { cases = GoldenDataset.Load(path); }
            catch (InvalidDataException ex) { Console.Error.WriteLine(ex.Message); return 1; }

            Console.WriteLine($"golden.json : {cases.Count} cas valides ({path})\n");
            Console.WriteLine($"{"",-16}" + string.Concat(GoldenDataset.MetricNames.Select(m => $"{m,8}")) + "   total");
            foreach (var cat in GoldenDataset.Categories)
            {
                var row = GoldenDataset.MetricNames.Select(m => cases.Count(c => c.Category == cat && c.Metric == m));
                Console.WriteLine($"{cat,-16}" + string.Concat(row.Select(n => $"{n,8}")) + $"{cases.Count(c => c.Category == cat),8}");
            }
            Console.WriteLine($"{"total",-16}" + string.Concat(GoldenDataset.MetricNames.Select(m => $"{cases.Count(c => c.Metric == m),8}")) + $"{cases.Count,8}\n");

            foreach (var w in GoldenDataset.CheckDistribution(cases)) Console.WriteLine($"⚠ {w}");

            var docIds = cases.Where(c => c.ExpectedDocId is not null).Select(c => c.ExpectedDocId!).Distinct().Order().ToList();
            Console.WriteLine($"Documents attendus ({docIds.Count}) : {string.Join(", ", docIds)}");
            var missing = GoldenDataset.MissingDocuments(cases, s.Resolve(s.Paths.Corpus));
            if (missing is null)
                Console.WriteLine("Corpus absent : vérification des expectedDocId impossible pour l'instant (à refaire quand A a livré corpus/).");
            else if (missing.Count == 0)
                Console.WriteLine("Tous les expectedDocId existent dans corpus/.");
            else
            {
                Console.WriteLine($"⚠ expectedDocId absents de corpus/ : {string.Join(", ", missing)}");
                return 1;
            }
            return 0;
        }

        // -------------------------------------------------------------------- run
        public static async Task<int> RunAsync(EvalSettings s, Cli cli, CancellationToken ct)
        {
            var version = cli.Get("version") ?? cli.Positional.FirstOrDefault() ?? "v1";
            var assistantKind = cli.Get("assistant") ?? "fake";
            var label = assistantKind == "fake" ? $"fake-{version}" : version;
            var passes = cli.GetInt("passes") ?? Math.Max(1, s.Judge.Passes);

            var golden = GoldenDataset.Load(s.Resolve(s.Paths.Golden));
            foreach (var w in GoldenDataset.CheckDistribution(golden)) Console.WriteLine($"⚠ golden.json : {w}");
            if (GoldenDataset.MissingDocuments(golden, s.Resolve(s.Paths.Corpus)) is { Count: > 0 } missing)
                Console.WriteLine($"⚠ expectedDocId absents de corpus/ : {string.Join(", ", missing)}");

            var cases = golden;
            if (cli.Get("only") is { } only)
            {
                var ids = only.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet();
                cases = golden.Where(c => ids.Contains(c.Id)).ToList();
            }

            var outDir = OutputDir(s, label);
            RecordedAssistant? replay = null;
            if (cli.Flag("reuse-answers"))
            {
                // Réponses figées : on recalcule les métriques (juge compris) sans rappeler l'assistant.
                var recordedPath = ResultFiles.JsonPath(outDir, label);
                if (!File.Exists(recordedPath))
                {
                    Console.WriteLine($"--reuse-answers : {recordedPath} n'existe pas, lancez d'abord le run sans cette option.");
                    return 1;
                }
                replay = new RecordedAssistant(ResultFiles.ReadJson(recordedPath));
                Console.WriteLine($"Réponses reprises de results-{label}.json (générées le {replay.Recorded.StartedAt:yyyy-MM-dd HH:mm} UTC) : l'assistant n'est pas rappelé.");
            }

            using var tracer = cli.Flag("no-trace") ? null : Telemetry.Start(s.Tracing);
            TpEvals.Core.IAssistant assistant = replay ?? Composition.CreateAssistant(assistantKind, version, s, golden);
            var embedder = Composition.CreateEmbedder(s);
            var cosine = embedder is null ? null : new CosineMetric(embedder);

            JudgePasses? judge = null;
            if (cli.Flag("no-judge"))
                Console.WriteLine("Juge : désactivé (--no-judge)");
            else if (cases.Any(c => c.Metric == "judge"))
            {
                var (j, message) = await JudgeFactory.CreateAsync(s);
                Console.WriteLine($"Juge : {message}");
                if (j is not null) judge = new JudgePasses(j, JudgeCache.Load(Path.Combine(outDir, "judge-cache.json")));
            }

            Console.WriteLine($"Run « {label} » : {cases.Count} cas, assistant {assistantKind}, traces {(tracer is null ? "désactivées" : $"→ {s.Tracing.OtlpEndpoint}")}\n");
            var runner = new EvalRunner(assistant, cosine, judge,
                new RunOptions(label, version, assistantKind, passes, s.Metrics.CosineThreshold, s.Metrics.JudgePassScore),
                Console.Out);
            var run = await runner.RunAsync(cases, ct);
            if (replay is not null)
            {
                replay.RestoreLatencies(run);
                run.StartedAt = replay.Recorded.StartedAt;
                run.Warnings.Add($"réponses générées le {replay.Recorded.StartedAt:yyyy-MM-dd HH:mm} UTC et rejouées (--reuse-answers) : métriques recalculées sans rappeler l'assistant, latences d'origine");
            }

            // Un run partiel (--only) n'écrase jamais les résultats complets ; il partage le cache du juge.
            var fileLabel = cli.Get("only") is null ? label : $"{label}-partiel";
            ResultFiles.WriteJson(run, ResultFiles.JsonPath(outDir, fileLabel));
            ResultFiles.WriteCsv(run, ResultFiles.CsvPath(outDir, fileLabel));
            var summary = Reports.Summary(run);
            await File.WriteAllTextAsync(Path.Combine(outDir, $"summary-{fileLabel}.md"), summary, ct);

            var reliability = run.Cases.Where(c => c.JudgeScores.Count >= 2)
                .Select(c => new Reports.ReliabilityItem(c.Id, c.Category, c.Metric, c.JudgeScores, c.Metric == "judge" ? null : c.Passed))
                .ToList();
            if (reliability.Count > 0 && run.JudgeId is not null)
            {
                await File.WriteAllTextAsync(Path.Combine(outDir, $"judge-reliability-{fileLabel}.md"),
                    Reports.Reliability(label, run.JudgeId, s.Metrics.JudgePassScore, reliability, run.IsFake), ct);
                await File.WriteAllTextAsync(Path.Combine(outDir, $"judge-reliability-{fileLabel}.csv"), Reports.ReliabilityCsv(reliability), ct);
            }

            Console.WriteLine();
            Console.WriteLine(summary[..summary.IndexOf("## Détail par cas", StringComparison.Ordinal)].TrimEnd());
            if (judge is not null) Console.WriteLine($"\nJuge : {judge.ApiCalls} appel(s) API, {judge.CacheHits} note(s) reprise(s) du cache.");
            Console.WriteLine($"\nFichiers écrits dans {outDir} : results-{fileLabel}.csv, results-{fileLabel}.json, summary-{fileLabel}.md");
            return 0;
        }

        // -------------------------------------------------------------------- compare
        public static int Compare(EvalSettings s, Cli cli)
        {
            var a = cli.Positional.ElementAtOrDefault(0) ?? "v1";
            var b = cli.Positional.ElementAtOrDefault(1) ?? "v2";
            var runA = ResultFiles.ReadJson(ResultFiles.JsonPath(OutputDir(s, a), a));
            var runB = ResultFiles.ReadJson(ResultFiles.JsonPath(OutputDir(s, b), b));

            var report = Reports.Comparison(runA, runB);
            var path = Path.Combine(OutputDir(s, b), $"comparison-{a}-{b}.md");
            File.WriteAllText(path, report);
            Console.WriteLine(report);
            Console.WriteLine($"Écrit : {path}");
            return 0;
        }

        // -------------------------------------------------------------------- phoenix (palier 2)
        public static async Task<int> PhoenixAsync(EvalSettings s, Cli cli, CancellationToken ct)
        {
            var labels = new[] { cli.Positional.ElementAtOrDefault(0) ?? "v1", cli.Positional.ElementAtOrDefault(1) ?? "v2" };
            var runs = labels.Select(l => ResultFiles.ReadJson(ResultFiles.JsonPath(OutputDir(s, l), l))).ToList();
            var embedder = Composition.CreateEmbedder(s) ?? throw new InvalidOperationException("embedder indisponible");

            using var http = new HttpClient { BaseAddress = new Uri(s.Tracing.PhoenixUrl) };
            var export = new PhoenixExport(http, new CosineMetric(embedder));
            var datasetId = await export.UploadDatasetAsync(runs[0].Cases, ct);
            var a = await export.UploadRunAsync(datasetId, runs[0], ct);
            var b = await export.UploadRunAsync(datasetId, runs[1], ct);

            Console.WriteLine($"| Évaluation | {a.Version} | {b.Version} |");
            Console.WriteLine("|---|---|---|");
            Console.WriteLine($"| reussite ({runs[0].Cases.Count} cas) | {a.PassRate:0.00} | {b.PassRate:0.00} |");
            Console.WriteLine($"| cosinus ({a.Cosines.Count} cas à référence rédigée) | {a.Cosines.Values.Average():0.00} | {b.Cosines.Values.Average():0.00} |");
            Console.WriteLine("\n| Cas | Métrique | Verdicts | Cosinus | |\n|---|---|---|---|---|");
            foreach (var (c, d) in runs[0].Cases.Zip(runs[1].Cases).Where(p => PhoenixExport.HasTextReference(p.First)))
                Console.WriteLine($"| {c.Id} | {c.Metric} | {Mark(c)} → {Mark(d)} | {a.Cosines[c.Id]:0.00} → {b.Cosines[d.Id]:0.00} | {b.Cosines[d.Id] - a.Cosines[c.Id]:+0.00;-0.00} |");
            Console.WriteLine($"\nComparaison : {s.Tracing.PhoenixUrl}/datasets/{datasetId}/compare?experimentId={a.ExperimentId}&experimentId={b.ExperimentId}");
            return 0;

            static string Mark(CaseResult c) => c.Passed == true ? "réussi" : "raté";
        }

        // -------------------------------------------------------------------- phoenix-evals (palier 3)
        public static async Task<int> PhoenixEvalsAsync(EvalSettings s, Cli cli, CancellationToken ct)
        {
            var label = cli.Positional.FirstOrDefault() ?? "v1";
            var outDir = OutputDir(s, label);
            var run = ResultFiles.ReadJson(ResultFiles.JsonPath(outDir, label));
            var ourJudgeId = run.JudgeId ?? throw new InvalidDataException($"le run « {label} » n'a pas été noté par le juge.");

            // On relit les notes de notre juge, sans le rappeler. Il faut qu'il ait noté tous les cas.
            var ourCache = JudgeCache.Load(Path.Combine(outDir, "judge-cache.json"));
            var ours = run.Cases.ToDictionary(c => c.Id, c => ourCache.AllPasses(label, c.Id, ourJudgeId, c.Answer));
            if (ours.Where(o => o.Value.Count == 0).Select(o => o.Key).ToList() is { Count: > 0 } missing)
            {
                Console.Error.WriteLine($"Notre juge n'a pas noté {string.Join(", ", missing)} : lancez d'abord « reliability {label} --all --passes 2 ».");
                return 1;
            }

            var (judge, message) = await JudgeFactory.CreateAsync(s);
            Console.WriteLine($"Juge : {message}");
            if (judge is null) return 1;

            if (judge.Id != ourJudgeId)
            {
                // Avec deux modèles différents, on ne saurait pas si l'écart vient du prompt ou du modèle.
                Console.Error.WriteLine($"Le run « {label} » a été noté par {ourJudgeId} : utilisez le même modèle (GROQ_API_KEY est-elle définie ?).");
                return 1;
            }

            var evaluators = await PhoenixEvaluator.LoadAsync(s.Resolve("src/Evals/prompts/phoenix"));
            var cache = JudgeCache.Load(Path.Combine(outDir, "phoenix-evals-cache.json"));
            var items = new List<EvaluatorComparison.Item>();
            foreach (var c in run.Cases)
            {
                var verdicts = new Dictionary<string, JudgeVerdict>();
                foreach (var evaluator in evaluators)
                {
                    var key = $"{label}|{c.Id}|{evaluator.Name}|{judge.Id}";
                    if (!cache.TryGet(key, c.Answer, out var verdict))
                    {
                        try
                        {
                            verdict = await judge.AskAsync(evaluator.BuildMessages(c), evaluator.Parse, ct);
                        }
                        catch (Exception ex) when (ex is JudgeUnavailableException or JudgeFormatException)
                        {
                            // Pas de rapport partiel : un taux de désaccord sur quelques cas serait trompeur.
                            Console.Error.WriteLine($"Arrêt à {c.Id} ({evaluator.Name}) : {ex.Message}\nLes réponses obtenues sont en cache : relancez la même commande pour continuer.");
                            return 1;
                        }
                        cache.Put(key, c.Answer, verdict);
                    }
                    verdicts[evaluator.Name] = verdict;
                }
                var item = new EvaluatorComparison.Item(c, ours[c.Id], verdicts["hallucination"], verdicts["correctness"], run.JudgePassScore);
                items.Add(item);
                Console.WriteLine($"  {c.Id} notre juge {(item.OursPassed ? "réussi" : "raté"),-6} Phoenix {(item.PhoenixPassed ? "réussi" : "raté"),-6} {(item.Agree ? "" : "<- désaccord")}");
            }

            var report = EvaluatorComparison.Report(label, ourJudgeId, judge.Id, items);
            var path = Path.Combine(outDir, $"phoenix-evals-{label}.md");
            await File.WriteAllTextAsync(path, report, ct);
            Console.WriteLine($"\n{report}\nÉcrit : {path}");
            return 0;
        }

        // -------------------------------------------------------------------- reliability (B6)
        public static async Task<int> ReliabilityAsync(EvalSettings s, Cli cli, CancellationToken ct)
        {
            var label = cli.Positional.FirstOrDefault() ?? cli.Get("version") ?? "v1";
            var passes = cli.GetInt("passes") ?? 5;
            var temperature = cli.GetDouble("temperature");
            var all = cli.Flag("all");
            var outDir = OutputDir(s, label);
            var run = ResultFiles.ReadJson(ResultFiles.JsonPath(outDir, label));

            using var tracer = cli.Flag("no-trace") ? null : Telemetry.Start(s.Tracing);
            var (judge, message) = await JudgeFactory.CreateAsync(s, temperature);
            Console.WriteLine($"Juge : {message}");
            if (judge is null) return 1;

            var passer = new JudgePasses(judge, JudgeCache.Load(Path.Combine(outDir, "judge-cache.json")));
            var items = new List<Reports.ReliabilityItem>();
            foreach (var c in run.Cases.Where(c => c.Error is null && (all || c.Metric == "judge")))
            {
                var input = new JudgeInput(c.Question, c.Expected, c.Answer,
                    c.Chunks.Select(ch => new TpEvals.Core.RetrievedChunk(ch.DocId, ch.Text, ch.Score)).ToList());
                try
                {
                    var verdicts = await passer.RunAsync(label, c.Id, input, passes, ct);
                    var scores = verdicts.Select(v => v.Score).ToList();
                    items.Add(new Reports.ReliabilityItem(c.Id, c.Category, c.Metric, scores, c.Metric == "judge" ? null : c.Passed));
                    Console.WriteLine($"  {c.Id} {c.Category,-14} {c.Metric,-6} notes : {string.Join(" ", scores)}");
                }
                catch (JudgeUnavailableException ex)
                {
                    Console.Error.WriteLine($"Arrêt : {ex.Message}");
                    break;
                }
            }

            var suffix = $"-t{(temperature ?? s.Judge.Temperature).ToString(CultureInfo.InvariantCulture)}{(all ? "-all" : "")}";
            var report = Reports.Reliability(label, judge.Id, s.Metrics.JudgePassScore, items, run.IsFake);
            await File.WriteAllTextAsync(Path.Combine(outDir, $"judge-reliability-{label}{suffix}.md"), report, ct);
            await File.WriteAllTextAsync(Path.Combine(outDir, $"judge-reliability-{label}{suffix}.csv"), Reports.ReliabilityCsv(items), ct);
            Console.WriteLine();
            Console.WriteLine(report);
            Console.WriteLine($"Juge : {passer.ApiCalls} appel(s) API, {passer.CacheHits} note(s) reprise(s) du cache.");
            return 0;
        }
    }
}

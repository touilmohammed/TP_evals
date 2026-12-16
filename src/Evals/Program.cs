using TpEvals.Core;
using TpEvals.Evals;

IAssistant assistant = new FakeAssistant();

var answer = await assistant.AskAsync("Quel est le délai de remboursement ?");
Console.WriteLine($"[{answer.Version}] {answer.Text}");
Console.WriteLine($"Exact match : {Metrics.ExactMatch(answer.Text, "14 jours")}");

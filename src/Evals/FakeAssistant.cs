using TpEvals.Core;

namespace TpEvals.Evals;

/// <summary>Faux assistant à réponse fixe, en attendant le vrai RagAssistant.</summary>
public class FakeAssistant : IAssistant
{
    public Task<Answer> AskAsync(string question)
    {
        var chunk = new RetrievedChunk("remboursement", "Le délai de remboursement est de 14 jours.", 0.9);
        return Task.FromResult(new Answer("14 jours", [chunk], "fake"));
    }
}

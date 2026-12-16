namespace TpEvals.Evals;

public static class Metrics
{
    /// <summary>1 si la réponse est identique à l'attendu (casse et espaces de bord ignorés), sinon 0.</summary>
    public static double ExactMatch(string answer, string expected) =>
        string.Equals(answer.Trim(), expected.Trim(), StringComparison.OrdinalIgnoreCase) ? 1 : 0;

    /// <summary>1 si la réponse contient la phrase exigée, sinon 0.</summary>
    public static double ContainsRule(string answer, string required) =>
        answer.Contains(required, StringComparison.OrdinalIgnoreCase) ? 1 : 0;
}

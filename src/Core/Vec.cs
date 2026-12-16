namespace TpEvals.Core;

public static class Vec
{
    /// <summary>Similarité cosinus : produit scalaire divisé par le produit des normes.</summary>
    public static double Cosine(float[] a, float[] b)
    {
        if (a.Length != b.Length)
            throw new ArgumentException($"Dimensions différentes : {a.Length} et {b.Length}.");

        double dot = 0, normA = 0, normB = 0;
        for (int i = 0; i < a.Length; i++)
        {
            dot += (double)a[i] * b[i];
            normA += (double)a[i] * a[i];
            normB += (double)b[i] * b[i];
        }

        // Un vecteur nul n'a pas de direction : on renvoie 0 plutôt que NaN.
        if (normA == 0 || normB == 0) return 0;
        return dot / (Math.Sqrt(normA) * Math.Sqrt(normB));
    }
}

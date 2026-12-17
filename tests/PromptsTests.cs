using TpEvals.Pipeline;

namespace TpEvals.Tests;

/// <summary>L'interface affiche les prompts lus par l'assistant : les deux versions doivent exister et différer.</summary>
public class PromptsTests
{
    [Fact]
    public async Task Les_prompts_v1_et_v2_sont_lus_et_different()
    {
        var v1 = await RagAssistant.ReadPromptAsync("v1");
        var v2 = await RagAssistant.ReadPromptAsync("v2");

        Assert.StartsWith("Tu es l'assistant du support client de Cinéo", v1);
        Assert.StartsWith("Tu es l'assistant du support client de Cinéo", v2);
        Assert.True(v2.Length > v1.Length);
        Assert.DoesNotContain('\r', v2);
    }

    [Fact]
    public async Task Une_version_inconnue_est_refusee() =>
        await Assert.ThrowsAsync<ArgumentException>(() => RagAssistant.ReadPromptAsync("v3"));
}

using System;
using System.Collections.Generic;

namespace Psita;

// Informa os frames e a mistura visual no instante consultado.
public readonly record struct PetAnimationSample(int Frame, int PreviousFrame, float Blend);

/// <summary>Define uma sequência com duração própria para cada pose.</summary>
public sealed class PetAnimation
{
    private readonly int[] _order;
    private readonly double[] _holds;
    public string Key { get; }
    public IReadOnlyList<string> Frames { get; }
    public double Duration { get; }
    public double TransitionSeconds { get; }

    // Retorna pelos frames intermediários para evitar um salto no fim do ciclo.
    internal PetAnimation(string key, string prefix, int count, double transition, params double[] holds)
    {
        Key = key;
        var paths = new string[count];
        for (int index = 0; index < count; index++)
            paths[index] = prefix == "ovo" ? "res://assets/pets/ovo.png" : $"res://assets/pet_anim/{prefix}_{index + 1}.png";
        Frames = Array.AsReadOnly(paths);
        _order = count == 3 ? new[] { 0, 1, 2, 1 } : count == 2 ? new[] { 0, 1 } : new[] { 0 };
        _holds = holds;
        TransitionSeconds = transition;
        foreach (double hold in holds) Duration += hold;
    }

    // Consulta o relógio absoluto para manter o ritmo mesmo quando algum frame atrasa.
    public PetAnimationSample Sample(double seconds)
    {
        seconds = double.IsFinite(seconds) ? Math.Max(0, seconds) : 0;
        double position = seconds % Duration;
        for (int step = 0; step < _order.Length; step++)
        {
            if (position < _holds[step] || step == _order.Length - 1)
            {
                int previous = _order[(step + _order.Length - 1) % _order.Length];
                // Começa pela primeira pose inteira, sem antecipar o fim da sequência.
                float blend = TransitionSeconds == 0 || (step == 0 && seconds < _holds[0])
                    ? 1 : (float)Math.Clamp(position / TransitionSeconds, 0, 1);
                blend = blend * blend * (3 - 2 * blend);
                return new PetAnimationSample(_order[step], previous, blend);
            }
            position -= _holds[step];
        }
        return new PetAnimationSample(0, 0, 1);
    }
}

/// <summary>Relaciona os estados do jogo às animações fornecidas.</summary>
public static class PetAnimations
{
    // Mantém o ovo original; os demais estados usam somente pet_anim.
    private static readonly PetAnimation Egg = new("ovo", "ovo", 1, 0, 1);
    private static readonly Dictionary<string, PetAnimation> Animations = new()
    {
        ["padrao"] = new("padrao", "padrao", 3, .055, 1.8, .10, .16, .10),
        ["com_fome"] = new("com_fome", "fome", 3, .06, .55, .16, .22, .16),
        ["sujin"] = new("sujin", "sujin", 3, .055, 1.2, .12, .16, .12),
        ["cansado"] = new("cansado", "cansado", 3, .08, .85, .22, .40, .22),
        ["entediado"] = new("entediado", "entediado", 3, .06, 1.2, .16, .24, .16),
        ["contente"] = new("contente", "contente", 3, .06, .26, .18, .26, .18),
        ["banhado"] = new("banhado", "banhado", 3, .06, .32, .16, .22, .16),
        // A alimentação usa os dois frames recebidos até chegar a terceira arte.
        ["alimentado"] = new("alimentado", "alimentado", 2, .06, .32, .32),
        ["dormindo"] = new("dormindo", "dormindo", 3, .16, .75, .60, .75, .60),
    };

    // Separa o sono ativo do cansaço e protege contra humores desconhecidos.
    public static PetAnimation Resolve(string stage, string mood, bool sleeping = false) => stage == "ovo"
        ? Egg : sleeping ? Animations["dormindo"] : Animations.GetValueOrDefault(mood, Animations["padrao"]);
}

using Godot;
using System;
using System.Collections.Generic;

namespace Psita.Tests;

/// <summary>Confere as artes e o ciclo de cada animação.</summary>
public static class AnimationTests
{
    // Verifica os arquivos reais para impedir frames ausentes ou transparentes.
    public static void Run(TestContext context)
    {
        var prefixes = new Dictionary<string, string>
        {
            ["padrao"] = "padrao", ["com_fome"] = "fome", ["sujin"] = "sujin",
            ["cansado"] = "cansado", ["entediado"] = "entediado", ["contente"] = "contente",
            ["alimentado"] = "alimentado", ["banhado"] = "banhado", ["dormindo"] = "dormindo",
        };
        foreach (var pair in prefixes)
        {
            var animation = PetAnimations.Resolve("filhote", pair.Key);
            int count = pair.Key == "alimentado" ? 2 : 3;
            context.Expect(animation.Key == pair.Key && animation.Frames.Count == count,
                "quantidade de frames recebidos: " + pair.Key);
            for (int index = 0; index < count; index++)
            {
                string expected = $"res://assets/pet_anim/{pair.Value}_{index + 1}.png";
                context.Expect(animation.Frames[index] == expected && ResourceLoader.Exists(expected), "frame original disponível: " + expected);
                var texture = GD.Load<Texture2D>(expected);
                context.Expect(texture != null && texture.GetSize() == new Vector2(300, 300), "frame mantém a tela de 300 pixels: " + expected);
                if (texture == null) continue;
                using var image = texture.GetImage();
                if (image.IsCompressed()) image.Decompress();
                image.Convert(Image.Format.Rgba8);
                int visible = 0;
                byte[] pixels = image.GetData();
                for (int offset = 3; offset < pixels.Length; offset += 4)
                    if (pixels[offset] > 0) visible++;
                context.Expect(visible > 15_000 && visible < 35_000, "frame contém a calopsita completa: " + expected);
            }

            // Percorre vários ciclos, incluindo tempos muito adiantados e inválidos.
            var visited = new HashSet<int>();
            bool valid = true;
            bool smooth = false;
            for (double time = 0; time < animation.Duration * 3; time += .01)
            {
                var sample = animation.Sample(time);
                visited.Add(sample.Frame);
                valid &= sample.Frame >= 0 && sample.Frame < count && sample.PreviousFrame >= 0
                    && sample.PreviousFrame < count && sample.Blend is >= 0 and <= 1;
                smooth |= sample.Blend is > 0 and < 1;
            }
            context.Expect(valid && visited.Count == count, "ciclo usa todas as poses válidas: " + pair.Key);
            context.Expect(smooth && animation.Sample(0) == new PetAnimationSample(0, 1, 1), "começo inteiro e transições suaves: " + pair.Key);
            context.Expect(animation.Sample(-1).Frame == 0 && animation.Sample(double.NaN).Frame == 0, "tempo inválido mantém primeira pose: " + pair.Key);
            context.Expect(animation.Sample(animation.Duration * 10_000 + .025).Frame == animation.Sample(.025).Frame,
                "relógio longo mantém o ciclo: " + pair.Key);
        }

        // O sono possui arte própria; o ovo e os nomes antigos continuam compatíveis.
        context.Expect(PetAnimations.Resolve("filhote", "cansado", true).Key == "dormindo", "dormir seleciona a animação própria");
        context.Expect(PetAnimations.Resolve("filhote", "cansado").Key == "cansado", "cansaço acordado mantém outra animação");
        context.Expect(PetAnimations.Resolve("filhote", "desconhecido").Key == "padrao", "humor desconhecido usa padrão");
        var egg = PetAnimations.Resolve("ovo", "contente", true);
        context.Expect(egg.Frames.Count == 1 && egg.Frames[0] == "res://assets/pets/ovo.png"
            && egg.Sample(100).Frame == 0, "ovo preserva sua arte original estática");
    }
}

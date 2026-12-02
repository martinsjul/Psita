using System;
using Godot;

namespace Calopset;

/// <summary>Gera a melodia da atividade Música.</summary>
public partial class Melody : AudioStreamPlayer
{
    // Reutiliza o áudio gerado nas próximas reproduções.
    private AudioStreamWav? _tune;

    // Gera a melodia uma vez e inicia a reprodução.
    public void PlayTune()
    {
        _tune ??= CreateTune();
        Stream = _tune;
        VolumeDb = -12;
        Play();
    }

    // Converte a sequência de notas em áudio mono de 16 bits.
    private static AudioStreamWav CreateTune()
    {
        // Define a frequência das notas e a duração de cada uma.
        const int sampleRate = 22050;
        const double noteDuration = 0.24;
        double[] notes = { 523.25, 659.25, 783.99, 659.25, 587.33, 698.46, 783.99, 1046.5 };
        int noteSamples = (int)(sampleRate * noteDuration);
        // Reserva dois bytes para cada amostra de áudio.
        var samples = new byte[noteSamples * notes.Length * 2];
        // Gera as amostras de cada nota.
        for (int note = 0; note < notes.Length; note++)
        {
            for (int index = 0; index < noteSamples; index++)
            {
                double time = (double)index / sampleRate;
                // Suaviza o início e o fim da nota para evitar estalos.
                double envelope = Math.Min(time / 0.025, 1) * Math.Max(0, 1 - time / noteDuration);
                double wave = Math.Sin(Math.Tau * notes[note] * time) * envelope * 0.18;
                int value = (int)(wave * 32767);
                // Grava a amostra começando pelo byte menos significativo.
                int offset = (note * noteSamples + index) * 2;
                samples[offset] = (byte)(value & 0xff);
                samples[offset + 1] = (byte)((value >> 8) & 0xff);
            }
        }
        // Entrega os dados no formato de áudio usado pelo Godot.
        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = sampleRate,
            Stereo = false,
            Data = samples,
        };
    }
}

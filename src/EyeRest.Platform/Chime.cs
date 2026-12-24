using System.IO;
using System.Media;
using EyeRest.Contracts;

namespace EyeRest.Platform;

/// <summary>Two soft notes generated in memory.</summary>
public sealed class Chime : IChime
{
    private const int Rate = 22050;
    private SoundPlayer? _player;

    public void Play()
    {
        try
        {
            _player ??= new SoundPlayer(new MemoryStream(Wave()));
            _player.Play();
        }
        catch (Exception)
        {
            // A missing or busy audio device must never disturb the break.
            _player = null;
        }
    }

    /// <summary>16-bit mono WAV.</summary>
    internal static byte[] Wave()
    {
        var samples = new short[Rate * 7 / 10];
        Note(659.25, 0);        // E5
        Note(880.00, Rate / 6); // A5

        var data = samples.Length * 2;
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write("RIFF"u8);
        w.Write(36 + data);
        w.Write("WAVEfmt "u8);
        w.Write(16);
        w.Write((short)1);  // PCM
        w.Write((short)1);  // mono
        w.Write(Rate);
        w.Write(Rate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(data);
        foreach (var sample in samples) w.Write(sample);
        w.Flush();
        return stream.ToArray();

        void Note(double hz, int start)
        {
            for (var i = start; i < samples.Length; i++)
            {
                var t = (i - start) / (double)Rate;
                var attack = Math.Min(1, t / 0.02);
                var tail = Math.Min(1, (samples.Length - i) / (Rate * 0.05)); // no click at the end
                var level = 0.14 * attack * tail * Math.Exp(-t * 6);
                samples[i] += (short)(level * short.MaxValue * Math.Sin(2 * Math.PI * hz * t));
            }
        }
    }
}

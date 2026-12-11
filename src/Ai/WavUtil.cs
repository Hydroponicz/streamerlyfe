using System;
using System.IO;
using System.Text;

namespace StreamerLyfe;

public static class WavUtil
{
    /// <summary>
    /// Converts interleaved 16-bit PCM (as recorded by Godot) to a 16 kHz mono 16-bit WAV file,
    /// which is what whisper.cpp expects.
    /// </summary>
    public static byte[] ToWhisperWav(byte[] pcm16, int sourceRate, bool stereo)
    {
        int channels = stereo ? 2 : 1;
        int frames = pcm16.Length / (2 * channels);
        var mono = new float[frames];
        for (int i = 0; i < frames; i++)
        {
            float sum = 0;
            for (int c = 0; c < channels; c++)
                sum += BitConverter.ToInt16(pcm16, (i * channels + c) * 2) / 32768f;
            mono[i] = sum / channels;
        }

        const int targetRate = 16000;
        int outFrames = (int)((long)frames * targetRate / Math.Max(1, sourceRate));
        var outPcm = new byte[outFrames * 2];
        double ratio = (double)sourceRate / targetRate;
        for (int i = 0; i < outFrames; i++)
        {
            double src = i * ratio;
            int i0 = (int)src;
            int i1 = Math.Min(i0 + 1, frames - 1);
            float t = (float)(src - i0);
            float v = i0 < frames ? mono[i0] * (1 - t) + mono[i1] * t : 0f;
            short s = (short)Math.Clamp((int)(v * 32767f), short.MinValue, short.MaxValue);
            outPcm[i * 2] = (byte)(s & 0xff);
            outPcm[i * 2 + 1] = (byte)((s >> 8) & 0xff);
        }
        return WrapWav(outPcm, targetRate, 1);
    }

    public static byte[] WrapWav(byte[] pcm16, int rate, int channels)
    {
        using var ms = new MemoryStream(44 + pcm16.Length);
        using var w = new BinaryWriter(ms);
        w.Write(Encoding.ASCII.GetBytes("RIFF"));
        w.Write(36 + pcm16.Length);
        w.Write(Encoding.ASCII.GetBytes("WAVE"));
        w.Write(Encoding.ASCII.GetBytes("fmt "));
        w.Write(16);
        w.Write((short)1);
        w.Write((short)channels);
        w.Write(rate);
        w.Write(rate * channels * 2);
        w.Write((short)(channels * 2));
        w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data"));
        w.Write(pcm16.Length);
        w.Write(pcm16);
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Root-mean-square loudness of 16-bit PCM, 0..1. Used to skip silent recordings.</summary>
    public static float Rms(byte[] pcm16)
    {
        int n = pcm16.Length / 2;
        if (n == 0) return 0;
        double acc = 0;
        for (int i = 0; i < n; i++)
        {
            float v = BitConverter.ToInt16(pcm16, i * 2) / 32768f;
            acc += v * v;
        }
        return (float)Math.Sqrt(acc / n);
    }
}

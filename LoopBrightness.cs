using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace AnimationManager;

// Each sample is the mean full-range grayscale value of the loop at 12 Hz.
// Hash keys let existing libraries reuse bundled measurements even after migration or renaming.
sealed class LoopBrightness
{
    const int Rate = 12;
    const string SampleFilter = "fps=12,scale=96:54:flags=area,format=gray,scale=1:1:flags=area";
    static readonly SemaphoreSlim Analysis = new(1);
    readonly byte[] samples;
    readonly double reference;

    LoopBrightness(byte[] values)
    {
        samples = values;
        reference = values.Order().ElementAt(values.Length / 20);
    }

    public double ShadeAt(double seconds)
    {
        double frame = Math.Clamp(seconds * Rate, 0, samples.Length - 1);
        int index = (int)frame;
        double level = samples[index] + (samples[Math.Min(index + 1, samples.Length - 1)] - samples[index]) * (frame - index);
        return level <= reference ? 0 : Math.Min(.18, 1 - reference / level);
    }

    public static async Task<LoopBrightness> Load(string video)
    {
        string key;
        using (var stream = File.OpenRead(video))
            key = Convert.ToHexString(await SHA256.HashDataAsync(stream).ConfigureAwait(false)).ToLowerInvariant() + ".bin";
        string path = Path.Combine(AppContext.BaseDirectory, "brightness", key);
        if (!File.Exists(path))
        {
            string cache = Path.Combine(Path.GetTempPath(), "AnimationManager", "brightness-v1");
            path = Path.Combine(cache, key);
            await Analysis.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!File.Exists(path))
                {
                    Directory.CreateDirectory(cache);
                    string stage = Path.Combine(cache, Guid.NewGuid().ToString("N") + ".tmp");
                    try
                    {
                        await MediaImport.Run("ffmpeg", "-nostdin", "-v", "error", "-threads", "1", "-i", video, "-map", "0:v:0",
                            "-an", "-vf", SampleFilter, "-pix_fmt", "gray", "-f", "rawvideo", stage).ConfigureAwait(false);
                        try { File.Move(stage, path); }
                        catch (IOException) when (File.Exists(path)) { } // Another instance finished first.
                    }
                    finally { File.Delete(stage); }
                }
            }
            finally { Analysis.Release(); }
        }
        byte[] values = await File.ReadAllBytesAsync(path).ConfigureAwait(false);
        return values.Length == 0 ? null : new LoopBrightness(values);
    }
}
